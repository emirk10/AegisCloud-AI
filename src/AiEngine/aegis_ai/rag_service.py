"""Tenant-isolated RAG query service with prompt-injection guard and citations."""

from __future__ import annotations

from dataclasses import dataclass
import time
from typing import Protocol

from aegis_ai.embeddings import Embedder
from aegis_ai.llm import LlmProvider, RetrievedChunk
from aegis_ai.metrics import RAG_QUERIES_TOTAL, RAG_QUERY_DURATION_SECONDS
from aegis_ai.prompt_guard import evaluate_prompt


class VectorSearchProtocol(Protocol):
    def search_similar_chunks(
        self,
        tenant_id: str,
        query_embedding: list[float],
        top_k: int = 4,
        min_score: float = 0.05,
    ) -> list[RetrievedChunk]:
        ...


class PromptInjectionBlockedError(ValueError):
    def __init__(self, rule_name: str) -> None:
        self.rule_name = rule_name
        super().__init__(f"Query blocked by prompt-injection guardrail ({rule_name}).")


@dataclass(frozen=True)
class RagCitation:
    document_id: str
    file_name: str
    chunk_index: int
    score: float
    excerpt: str


@dataclass(frozen=True)
class RagQueryResult:
    answer: str
    citations: list[RagCitation]
    provider: str
    latency_ms: float


class RagQueryService:
    def __init__(
        self,
        db: VectorSearchProtocol,
        embedder: Embedder,
        llm_provider: LlmProvider,
    ) -> None:
        self._db = db
        self._embedder = embedder
        self._llm = llm_provider

    def query(self, tenant_id: str, question: str, top_k: int = 4) -> RagQueryResult:
        started = time.perf_counter()
        guard = evaluate_prompt(question)
        if not guard.is_safe:
            RAG_QUERIES_TOTAL.labels(status="blocked", provider=self._llm.provider_name).inc()
            raise PromptInjectionBlockedError(guard.matched_rule or "unknown")

        query_embedding = self._embedder.embed(question)
        chunks = self._db.search_similar_chunks(
            tenant_id=tenant_id,
            query_embedding=query_embedding,
            top_k=top_k,
        )

        answer = self._llm.generate_answer(question, chunks)
        citations = [
            RagCitation(
                document_id=c.document_id,
                file_name=c.file_name,
                chunk_index=c.chunk_index,
                score=c.score,
                excerpt=c.content[:220] + ("..." if len(c.content) > 220 else ""),
            )
            for c in chunks
        ]

        elapsed_sec = time.perf_counter() - started
        RAG_QUERY_DURATION_SECONDS.observe(elapsed_sec)
        RAG_QUERIES_TOTAL.labels(status="ok", provider=self._llm.provider_name).inc()

        return RagQueryResult(
            answer=answer,
            citations=citations,
            provider=self._llm.provider_name,
            latency_ms=round(elapsed_sec * 1000.0, 2),
        )
