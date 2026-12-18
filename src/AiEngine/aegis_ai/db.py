"""PostgreSQL + pgvector persistence adapter with strict tenant isolation."""

from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timezone
import json
import uuid
import psycopg

from aegis_ai.config import Settings
from aegis_ai.embeddings import format_pgvector
from aegis_ai.llm import RetrievedChunk


@dataclass(frozen=True)
class ChunkRecord:
    chunk_index: int
    content: str
    metadata: dict[str, object]
    embedding: list[float]


class VectorDatabase:
    def __init__(self, dsn: str) -> None:
        self._dsn = dsn

    @classmethod
    def from_settings(cls, settings: Settings) -> VectorDatabase:
        return cls(settings.postgres_dsn)

    def check_connection(self) -> bool:
        try:
            with psycopg.connect(self._dsn, connect_timeout=3) as conn:
                with conn.cursor() as cur:
                    cur.execute("SELECT 1")
                    cur.fetchone()
            return True
        except Exception:
            return False

    def mark_document_indexing(self, document_id: str, tenant_id: str) -> None:
        now = datetime.now(timezone.utc)
        with psycopg.connect(self._dsn) as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    UPDATE documents
                    SET status = 'Indexing', error_message = NULL, updated_at = %s
                    WHERE id = %s AND tenant_id = %s
                    """,
                    (now, document_id, tenant_id),
                )
            conn.commit()

    def save_indexed_document(
        self,
        document_id: str,
        tenant_id: str,
        chunks: list[ChunkRecord],
        pii_summary: dict[str, int],
    ) -> None:
        """Atomically replace chunks (idempotent on retry) and mark document Indexed."""
        now = datetime.now(timezone.utc)
        with psycopg.connect(self._dsn) as conn:
            with conn.cursor() as cur:
                cur.execute(
                    "DELETE FROM document_chunks WHERE document_id = %s AND tenant_id = %s",
                    (document_id, tenant_id),
                )
                for chunk in chunks:
                    cur.execute(
                        """
                        INSERT INTO document_chunks (id, document_id, tenant_id, chunk_index, content, metadata, embedding, created_at)
                        VALUES (%s, %s, %s, %s, %s, %s::jsonb, %s::vector, %s)
                        """,
                        (
                            str(uuid.uuid4()),
                            document_id,
                            tenant_id,
                            chunk.chunk_index,
                            chunk.content,
                            json.dumps(chunk.metadata),
                            format_pgvector(chunk.embedding),
                            now,
                        ),
                    )

                cur.execute(
                    """
                    UPDATE documents
                    SET status = 'Indexed',
                        chunk_count = %s,
                        pii_redaction_summary = %s::jsonb,
                        error_message = NULL,
                        updated_at = %s
                    WHERE id = %s AND tenant_id = %s
                    """,
                    (len(chunks), json.dumps(pii_summary), now, document_id, tenant_id),
                )
            conn.commit()

    def mark_document_failed(self, document_id: str, tenant_id: str, error_message: str) -> None:
        now = datetime.now(timezone.utc)
        with psycopg.connect(self._dsn) as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    UPDATE documents
                    SET status = 'Failed',
                        error_message = %s,
                        updated_at = %s
                    WHERE id = %s AND tenant_id = %s
                    """,
                    (error_message[:1000], now, document_id, tenant_id),
                )
            conn.commit()

    def search_similar_chunks(
        self,
        tenant_id: str,
        query_embedding: list[float],
        top_k: int = 4,
        min_score: float = 0.05,
    ) -> list[RetrievedChunk]:
        """Tenant-isolated pgvector cosine similarity search (mandatory WHERE tenant_id = %s)."""
        vector_literal = format_pgvector(query_embedding)
        clamped_k = max(1, min(top_k, 10))

        with psycopg.connect(self._dsn) as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    SELECT
                        c.document_id::text,
                        d.file_name,
                        c.chunk_index,
                        c.content,
                        (1.0 - (c.embedding <=> %s::vector)) AS similarity
                    FROM document_chunks c
                    INNER JOIN documents d
                        ON d.id = c.document_id AND d.tenant_id = c.tenant_id
                    WHERE c.tenant_id = %s
                      AND d.status = 'Indexed'
                    ORDER BY c.embedding <=> %s::vector ASC
                    LIMIT %s
                    """,
                    (vector_literal, tenant_id, vector_literal, clamped_k),
                )
                rows = cur.fetchall()

        results: list[RetrievedChunk] = []
        for doc_id, file_name, chunk_index, content, similarity in rows:
            score = float(similarity or 0.0)
            if score >= min_score:
                results.append(
                    RetrievedChunk(
                        document_id=doc_id,
                        file_name=file_name,
                        chunk_index=int(chunk_index),
                        content=content,
                        score=round(score, 4),
                    )
                )
        return results
