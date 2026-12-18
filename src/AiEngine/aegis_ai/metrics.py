"""Prometheus metrics for AegisCloud AI Engine."""

from prometheus_client import Counter, Histogram

PII_REDACTIONS_TOTAL = Counter(
    "aegis_ai_pii_redactions_total",
    "Total PII tokens redacted before embedding by category.",
    ["category"],
)

DOCUMENTS_INGESTED_TOTAL = Counter(
    "aegis_ai_documents_ingested_total",
    "Total documents processed by ingestion pipeline.",
    ["status"],
)

CHUNKS_INDEXED_TOTAL = Counter(
    "aegis_ai_chunks_indexed_total",
    "Total masked chunks indexed into pgvector.",
)

RAG_QUERIES_TOTAL = Counter(
    "aegis_ai_rag_queries_total",
    "Total internal RAG queries handled.",
    ["status", "provider"],
)

RAG_QUERY_DURATION_SECONDS = Histogram(
    "aegis_ai_rag_query_duration_seconds",
    "Latency of internal RAG vector retrieval and synthesis.",
    buckets=(0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1.0, 2.5, 5.0),
)
