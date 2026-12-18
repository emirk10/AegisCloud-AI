"""End-to-end document ingestion pipeline:
MinIO download -> text parse -> KVKK PII redaction -> chunking -> embedding -> pgvector upsert.
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timezone
import logging
from typing import Protocol
import uuid

from aegis_ai.chunker import chunk_text
from aegis_ai.db import ChunkRecord
from aegis_ai.embeddings import Embedder
from aegis_ai.metrics import (
    CHUNKS_INDEXED_TOTAL,
    DOCUMENTS_INGESTED_TOTAL,
    PII_REDACTIONS_TOTAL,
)
from aegis_ai.parser import extract_text
from aegis_ai.pii_redactor import redact_pii

logger = logging.getLogger("aegis_ai.ingestion")


class ObjectReaderProtocol(Protocol):
    def download_bytes(self, storage_key: str) -> bytes:
        ...


class IngestionDbProtocol(Protocol):
    def mark_document_indexing(self, document_id: str, tenant_id: str) -> None:
        ...

    def save_indexed_document(
        self,
        document_id: str,
        tenant_id: str,
        chunks: list[ChunkRecord],
        pii_summary: dict[str, int],
    ) -> None:
        ...

    def mark_document_failed(self, document_id: str, tenant_id: str, error_message: str) -> None:
        ...


@dataclass(frozen=True)
class DocumentUploadedMessage:
    event_id: str
    correlation_id: str
    document_id: str
    tenant_id: str
    file_name: str
    content_type: str
    storage_key: str
    size_bytes: int

    @classmethod
    def from_payload(cls, payload: dict[str, object]) -> DocumentUploadedMessage:
        return cls(
            event_id=str(payload["eventId"]),
            correlation_id=str(payload.get("correlationId") or ""),
            document_id=str(payload["documentId"]),
            tenant_id=str(payload["tenantId"]),
            file_name=str(payload["fileName"]),
            content_type=str(payload.get("contentType") or "application/octet-stream"),
            storage_key=str(payload["storageKey"]),
            size_bytes=int(payload.get("sizeBytes") or 0),
        )


@dataclass(frozen=True)
class IngestionOutcome:
    document_id: str
    tenant_id: str
    chunk_count: int
    pii_redaction_summary: dict[str, int]
    total_pii_redacted: int

    def to_indexed_event(self, correlation_id: str) -> dict[str, object]:
        return {
            "eventId": str(uuid.uuid4()),
            "correlationId": correlation_id,
            "occurredAt": datetime.now(timezone.utc).isoformat(),
            "documentId": self.document_id,
            "tenantId": self.tenant_id,
            "chunkCount": self.chunk_count,
            "piiRedactionSummary": self.pii_redaction_summary,
            "totalPiiRedacted": self.total_pii_redacted,
        }


class IngestionPipeline:
    def __init__(
        self,
        object_reader: ObjectReaderProtocol,
        db: IngestionDbProtocol,
        embedder: Embedder,
        chunk_size: int = 600,
        chunk_overlap: int = 100,
    ) -> None:
        self._object_reader = object_reader
        self._db = db
        self._embedder = embedder
        self._chunk_size = chunk_size
        self._chunk_overlap = chunk_overlap

    def process(self, message: DocumentUploadedMessage) -> IngestionOutcome:
        # Defense-in-depth: ensure storage key belongs to the message's tenant prefix
        expected_prefix = f"tenants/{message.tenant_id}/"
        if not message.storage_key.startswith(expected_prefix):
            raise ValueError(
                f"Tenant isolation violation: storageKey '{message.storage_key}' does not match tenant '{message.tenant_id}'."
            )

        self._db.mark_document_indexing(message.document_id, message.tenant_id)

        raw_bytes = self._object_reader.download_bytes(message.storage_key)
        raw_text = extract_text(message.file_name, raw_bytes)

        # ADR-002: KVKK PII redaction MUST run BEFORE chunking & vectorization
        redaction = redact_pii(raw_text)
        for category, count in redaction.counts.items():
            if count > 0:
                PII_REDACTIONS_TOTAL.labels(category=category).inc(count)

        text_chunks = chunk_text(
            redaction.masked_text,
            chunk_size=self._chunk_size,
            chunk_overlap=self._chunk_overlap,
        )
        if not text_chunks:
            raise ValueError("Chunker produced zero chunks after PII redaction.")

        embeddings = self._embedder.embed_batch([c.content for c in text_chunks])

        chunk_records = [
            ChunkRecord(
                chunk_index=chunk.chunk_index,
                content=chunk.content,
                metadata={
                    "fileName": message.file_name,
                    "charStart": chunk.char_start,
                    "charEnd": chunk.char_end,
                    "piiRedacted": redaction.total_redacted > 0,
                },
                embedding=vector,
            )
            for chunk, vector in zip(text_chunks, embeddings)
        ]

        self._db.save_indexed_document(
            document_id=message.document_id,
            tenant_id=message.tenant_id,
            chunks=chunk_records,
            pii_summary=redaction.counts,
        )

        DOCUMENTS_INGESTED_TOTAL.labels(status="Indexed").inc()
        CHUNKS_INDEXED_TOTAL.inc(len(chunk_records))

        logger.info(
            "Indexed document %s for tenant %s: %d chunks, %d PII tokens redacted (%s)",
            message.document_id,
            message.tenant_id,
            len(chunk_records),
            redaction.total_redacted,
            redaction.counts,
        )

        return IngestionOutcome(
            document_id=message.document_id,
            tenant_id=message.tenant_id,
            chunk_count=len(chunk_records),
            pii_redaction_summary=redaction.counts,
            total_pii_redacted=redaction.total_redacted,
        )
