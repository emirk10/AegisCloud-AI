# =============================================================================
# AegisCloud AI - Python AI & Data Engine (FastAPI RAG + Ingestion Worker)
# Non-root container image supporting both RAG API and RabbitMQ Worker modes
# =============================================================================

FROM python:3.11-slim AS runtime

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1

WORKDIR /app

# Create non-root user (Zero-Trust discipline)
RUN groupadd --gid 10001 aegis && \
    useradd --uid 10001 --gid 10001 --create-home --shell /usr/sbin/nologin aegis

COPY requirements.txt ./
RUN pip install --no-cache-dir -r requirements.txt

COPY aegis_ai/ ./aegis_ai/

RUN chown -R aegis:aegis /app

USER 10001:10001
EXPOSE 8000

CMD ["uvicorn", "aegis_ai.api:app", "--host", "0.0.0.0", "--port", "8000"]
