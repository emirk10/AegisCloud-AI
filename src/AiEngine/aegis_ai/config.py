from functools import lru_cache
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", env_file_encoding="utf-8", extra="ignore")

    # PostgreSQL (+ pgvector)
    postgres_host: str = "localhost"
    postgres_port: int = 5434
    postgres_db: str = "aegiscloud"
    postgres_user: str = "aegis_admin"
    postgres_password: str = "change_me_local_dev"

    # MinIO (S3-compatible object storage)
    minio_endpoint: str = "localhost:9000"
    minio_root_user: str = "aegis_minio"
    minio_root_password: str = "change_me_minio_dev"
    minio_bucket_raw: str = "aegis-raw-docs"
    minio_use_ssl: bool = False

    # RabbitMQ
    rabbitmq_host: str = "localhost"
    rabbitmq_port: int = 5672
    rabbitmq_user: str = "aegis_mq"
    rabbitmq_password: str = "change_me_mq_dev"
    rabbitmq_exchange: str = "aegis.events"
    rabbitmq_dlx: str = "aegis.dlx"
    rabbitmq_uploaded_queue: str = "aegis.documents.uploaded"
    rabbitmq_uploaded_routing_key: str = "document.uploaded"
    rabbitmq_uploaded_dlq: str = "aegis.documents.uploaded.dlq"
    rabbitmq_uploaded_dlq_routing_key: str = "document.uploaded.dlq"
    rabbitmq_indexed_routing_key: str = "document.indexed"
    rabbitmq_failed_routing_key: str = "document.indexing_failed"
    worker_max_retries: int = 3
    worker_retry_backoff_seconds: float = 1.0

    # Internal RAG Service & Pluggable AI
    ai_service_port: int = 8000
    ai_internal_api_key: str = "change_me_internal_service_key"
    llm_provider: str = "deterministic"  # deterministic | ollama
    ollama_base_url: str = "http://localhost:11434"
    ollama_model: str = "llama3.2:3b"
    embedding_provider: str = "deterministic"  # deterministic | sentence_transformers
    embedding_model: str = "sentence-transformers/all-MiniLM-L6-v2"
    embedding_dimensions: int = 384
    chunk_size: int = 600
    chunk_overlap: int = 100

    @property
    def postgres_dsn(self) -> str:
        return (
            f"host={self.postgres_host} port={self.postgres_port} "
            f"dbname={self.postgres_db} user={self.postgres_user} "
            f"password={self.postgres_password}"
        )


@lru_cache(maxsize=1)
def get_settings() -> Settings:
    return Settings()
