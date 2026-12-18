"""Internal-only FastAPI RAG Query Service (never exposed publicly)."""

from __future__ import annotations

import hmac
from fastapi import Depends, FastAPI, Header, HTTPException, Response, status
from prometheus_client import CONTENT_TYPE_LATEST, generate_latest
from pydantic import BaseModel, Field

from aegis_ai.config import Settings, get_settings
from aegis_ai.db import VectorDatabase
from aegis_ai.embeddings import create_embedder
from aegis_ai.llm import create_llm_provider
from aegis_ai.rag_service import PromptInjectionBlockedError, RagQueryService


class RagQueryRequest(BaseModel):
    tenant_id: str = Field(..., min_length=2, max_length=64, pattern=r"^[a-zA-Z0-9][a-zA-Z0-9_-]{1,63}$")
    question: str = Field(..., min_length=2, max_length=2000)
    top_k: int = Field(default=4, ge=1, le=10)


class CitationDto(BaseModel):
    document_id: str
    file_name: str
    chunk_index: int
    score: float
    excerpt: str


class RagQueryResponse(BaseModel):
    tenant_id: str
    answer: str
    citations: list[CitationDto]
    provider: str
    latency_ms: float


def create_app(
    settings: Settings | None = None,
    rag_service: RagQueryService | None = None,
    db: VectorDatabase | None = None,
) -> FastAPI:
    active_settings = settings or get_settings()
    active_db = db or VectorDatabase.from_settings(active_settings)
    active_rag = rag_service or RagQueryService(
        db=active_db,
        embedder=create_embedder(active_settings),
        llm_provider=create_llm_provider(active_settings),
    )

    app = FastAPI(
        title="AegisCloud AI — Internal RAG Service",
        version="1.0.0",
        description="Internal-only sovereign RAG service protected by X-Internal-Api-Key.",
    )

    def _require_internal_api_key(
        x_internal_api_key: str | None = Header(default=None, alias="X-Internal-Api-Key"),
    ) -> None:
        expected = active_settings.ai_internal_api_key
        if not x_internal_api_key or not hmac.compare_digest(x_internal_api_key, expected):
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or missing internal service API key.",
            )

    @app.get("/health/live")
    def health_live() -> dict[str, str]:
        return {"status": "Healthy"}

    @app.get("/health/ready")
    def health_ready(response: Response) -> dict[str, str]:
        if not active_db.check_connection():
            response.status_code = status.HTTP_503_SERVICE_UNAVAILABLE
            return {"status": "Unhealthy", "database": "Unreachable"}
        return {"status": "Healthy", "database": "Connected"}

    @app.get("/metrics")
    def metrics() -> Response:
        return Response(content=generate_latest(), media_type=CONTENT_TYPE_LATEST)

    @app.post(
        "/internal/rag/query",
        response_model=RagQueryResponse,
        dependencies=[Depends(_require_internal_api_key)],
    )
    def internal_rag_query(request: RagQueryRequest) -> RagQueryResponse:
        try:
            result = active_rag.query(
                tenant_id=request.tenant_id,
                question=request.question,
                top_k=request.top_k,
            )
        except PromptInjectionBlockedError as exc:
            raise HTTPException(
                status_code=status.HTTP_400_BAD_REQUEST,
                detail=str(exc),
            ) from exc

        return RagQueryResponse(
            tenant_id=request.tenant_id,
            answer=result.answer,
            citations=[
                CitationDto(
                    document_id=c.document_id,
                    file_name=c.file_name,
                    chunk_index=c.chunk_index,
                    score=c.score,
                    excerpt=c.excerpt,
                )
                for c in result.citations
            ],
            provider=result.provider,
            latency_ms=result.latency_ms,
        )

    return app


app = create_app()
