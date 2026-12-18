import pytest

from aegis_ai.db import ChunkRecord
from aegis_ai.embeddings import DeterministicHashEmbedder
from aegis_ai.ingestion_service import DocumentUploadedMessage, IngestionPipeline


class FakeObjectReader:
    def __init__(self, files: dict[str, bytes]) -> None:
        self._files = files

    def download_bytes(self, storage_key: str) -> bytes:
        return self._files[storage_key]


class FakeIngestionDb:
    def __init__(self) -> None:
        self.statuses: dict[str, str] = {}
        self.chunks_by_doc: dict[str, list[ChunkRecord]] = {}
        self.pii_summaries: dict[str, dict[str, int]] = {}

    def mark_document_indexing(self, document_id: str, tenant_id: str) -> None:
        self.statuses[document_id] = "Indexing"

    def save_indexed_document(
        self,
        document_id: str,
        tenant_id: str,
        chunks: list[ChunkRecord],
        pii_summary: dict[str, int],
    ) -> None:
        self.chunks_by_doc[document_id] = list(chunks)
        self.pii_summaries[document_id] = dict(pii_summary)
        self.statuses[document_id] = "Indexed"

    def mark_document_failed(self, document_id: str, tenant_id: str, error_message: str) -> None:
        self.statuses[document_id] = f"Failed:{error_message}"


def test_ingestion_pipeline_redacts_pii_before_vectorization_and_is_idempotent() -> None:
    doc_id = "11111111-1111-1111-1111-111111111111"
    storage_key = f"tenants/tenant-a/{doc_id}/sozlesme.md"
    raw_doc = (
        "# Kurumsal Sözleşme\n"
        "Çalışan TCKN: 10000000146, E-posta: gizli@turkcell-demo.com.tr, "
        "IBAN: TR33 0006 1005 1978 6457 8413 26.\n"
        "Bulut veri tabanı şifrelemesi KMS ile zorunludur."
    ).encode("utf-8")

    db = FakeIngestionDb()
    pipeline = IngestionPipeline(
        object_reader=FakeObjectReader({storage_key: raw_doc}),
        db=db,
        embedder=DeterministicHashEmbedder(384),
    )

    msg = DocumentUploadedMessage(
        event_id="evt-1",
        correlation_id="corr-1",
        document_id=doc_id,
        tenant_id="tenant-a",
        file_name="sozlesme.md",
        content_type="text/markdown",
        storage_key=storage_key,
        size_bytes=len(raw_doc),
    )

    first = pipeline.process(msg)
    second = pipeline.process(msg)  # Idempotent re-delivery

    assert first.chunk_count == second.chunk_count >= 1
    assert first.pii_redaction_summary["TCKN"] == 1
    assert first.pii_redaction_summary["EMAIL"] == 1
    assert first.pii_redaction_summary["IBAN"] == 1
    assert db.statuses[doc_id] == "Indexed"

    stored_chunks = db.chunks_by_doc[doc_id]
    assert len(stored_chunks) == first.chunk_count
    for chunk in stored_chunks:
        assert len(chunk.embedding) == 384
        assert "10000000146" not in chunk.content
        assert "gizli@turkcell-demo.com.tr" not in chunk.content
        assert "TR33 0006 1005 1978 6457 8413 26" not in chunk.content
        assert "[REDACTED_TCKN]" in chunk.content


def test_ingestion_pipeline_blocks_cross_tenant_storage_key() -> None:
    pipeline = IngestionPipeline(
        object_reader=FakeObjectReader({}),
        db=FakeIngestionDb(),
        embedder=DeterministicHashEmbedder(384),
    )

    bad_msg = DocumentUploadedMessage(
        event_id="evt-bad",
        correlation_id="corr-bad",
        document_id="22222222-2222-2222-2222-222222222222",
        tenant_id="tenant-b",
        file_name="steal.md",
        content_type="text/markdown",
        storage_key="tenants/tenant-a/22222222-2222-2222-2222-222222222222/steal.md",
        size_bytes=10,
    )

    with pytest.raises(ValueError, match="Tenant isolation violation"):
        pipeline.process(bad_msg)
