"""MinIO (S3-compatible) object storage reader for Ingestion Worker."""

from __future__ import annotations

from minio import Minio

from aegis_ai.config import Settings


class MinioObjectReader:
    def __init__(
        self,
        endpoint: str,
        access_key: str,
        secret_key: str,
        bucket_name: str,
        secure: bool = False,
    ) -> None:
        self._client = Minio(
            endpoint=endpoint,
            access_key=access_key,
            secret_key=secret_key,
            secure=secure,
        )
        self._bucket_name = bucket_name

    @classmethod
    def from_settings(cls, settings: Settings) -> MinioObjectReader:
        return cls(
            endpoint=settings.minio_endpoint,
            access_key=settings.minio_root_user,
            secret_key=settings.minio_root_password,
            bucket_name=settings.minio_bucket_raw,
            secure=settings.minio_use_ssl,
        )

    def download_bytes(self, storage_key: str) -> bytes:
        response = self._client.get_object(self._bucket_name, storage_key)
        try:
            return response.read()
        finally:
            response.close()
            response.release_conn()
