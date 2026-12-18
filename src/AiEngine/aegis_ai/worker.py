"""Standalone RabbitMQ Ingestion Worker (DocumentUploaded -> DocumentIndexed / DLQ)."""

from __future__ import annotations

from datetime import datetime, timezone
import json
import logging
import signal
import sys
import time
import uuid
import pika

from aegis_ai.config import Settings, get_settings
from aegis_ai.db import VectorDatabase
from aegis_ai.embeddings import create_embedder
from aegis_ai.ingestion_service import DocumentUploadedMessage, IngestionPipeline
from aegis_ai.metrics import DOCUMENTS_INGESTED_TOTAL
from aegis_ai.parser import DocumentParseError
from aegis_ai.storage import MinioObjectReader

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s %(levelname)s [%(name)s] %(message)s",
)
logger = logging.getLogger("aegis_ai.worker")


def _declare_topology(channel: pika.adapters.blocking_connection.BlockingChannel, settings: Settings) -> None:
    channel.exchange_declare(
        exchange=settings.rabbitmq_exchange,
        exchange_type="topic",
        durable=True,
    )
    channel.exchange_declare(
        exchange=settings.rabbitmq_dlx,
        exchange_type="direct",
        durable=True,
    )
    channel.queue_declare(queue=settings.rabbitmq_uploaded_dlq, durable=True)
    channel.queue_bind(
        queue=settings.rabbitmq_uploaded_dlq,
        exchange=settings.rabbitmq_dlx,
        routing_key=settings.rabbitmq_uploaded_dlq_routing_key,
    )
    channel.queue_declare(
        queue=settings.rabbitmq_uploaded_queue,
        durable=True,
        arguments={
            "x-dead-letter-exchange": settings.rabbitmq_dlx,
            "x-dead-letter-routing-key": settings.rabbitmq_uploaded_dlq_routing_key,
        },
    )
    channel.queue_bind(
        queue=settings.rabbitmq_uploaded_queue,
        exchange=settings.rabbitmq_exchange,
        routing_key=settings.rabbitmq_uploaded_routing_key,
    )


def _publish_event(
    channel: pika.adapters.blocking_connection.BlockingChannel,
    exchange: str,
    routing_key: str,
    payload: dict[str, object],
    correlation_id: str,
) -> None:
    channel.basic_publish(
        exchange=exchange,
        routing_key=routing_key,
        body=json.dumps(payload).encode("utf-8"),
        properties=pika.BasicProperties(
            delivery_mode=2,
            content_type="application/json",
            message_id=str(payload.get("eventId") or uuid.uuid4()),
            correlation_id=correlation_id,
        ),
    )


def run_worker(settings: Settings) -> None:
    db = VectorDatabase.from_settings(settings)
    reader = MinioObjectReader.from_settings(settings)
    embedder = create_embedder(settings)
    pipeline = IngestionPipeline(
        object_reader=reader,
        db=db,
        embedder=embedder,
        chunk_size=settings.chunk_size,
        chunk_overlap=settings.chunk_overlap,
    )

    stop_requested = False

    def _handle_signal(signum: int, _frame: object) -> None:
        nonlocal stop_requested
        logger.info("Received signal %s, shutting down worker gracefully...", signum)
        stop_requested = True

    signal.signal(signal.SIGTERM, _handle_signal)
    signal.signal(signal.SIGINT, _handle_signal)

    credentials = pika.PlainCredentials(settings.rabbitmq_user, settings.rabbitmq_password)
    params = pika.ConnectionParameters(
        host=settings.rabbitmq_host,
        port=settings.rabbitmq_port,
        credentials=credentials,
        heartbeat=60,
        blocked_connection_timeout=30,
    )

    while not stop_requested:
        connection = None
        try:
            logger.info("Connecting to RabbitMQ at %s:%s...", settings.rabbitmq_host, settings.rabbitmq_port)
            connection = pika.BlockingConnection(params)
            channel = connection.channel()
            _declare_topology(channel, settings)
            channel.basic_qos(prefetch_count=1)

            logger.info("Listening on queue '%s'...", settings.rabbitmq_uploaded_queue)

            for method, _props, body in channel.consume(
                queue=settings.rabbitmq_uploaded_queue,
                inactivity_timeout=1.0,
            ):
                if stop_requested:
                    break
                if method is None:
                    continue

                message: DocumentUploadedMessage | None = None
                try:
                    payload = json.loads(body.decode("utf-8"))
                    message = DocumentUploadedMessage.from_payload(payload)
                except Exception as parse_exc:
                    logger.error("Malformed message payload; sending to DLQ: %s", parse_exc)
                    channel.basic_nack(delivery_tag=method.delivery_tag, requeue=False)
                    continue

                last_error: Exception | None = None
                succeeded = False

                for attempt in range(1, settings.worker_max_retries + 1):
                    try:
                        outcome = pipeline.process(message)
                        _publish_event(
                            channel=channel,
                            exchange=settings.rabbitmq_exchange,
                            routing_key=settings.rabbitmq_indexed_routing_key,
                            payload=outcome.to_indexed_event(message.correlation_id),
                            correlation_id=message.correlation_id,
                        )
                        channel.basic_ack(delivery_tag=method.delivery_tag)
                        succeeded = True
                        break
                    except (DocumentParseError, ValueError) as permanent_exc:
                        # Non-retryable validation/parse failure
                        last_error = permanent_exc
                        break
                    except Exception as transient_exc:
                        last_error = transient_exc
                        logger.warning(
                            "Transient failure indexing document %s (attempt %d/%d): %s",
                            message.document_id,
                            attempt,
                            settings.worker_max_retries,
                            transient_exc,
                        )
                        if attempt < settings.worker_max_retries:
                            time.sleep(settings.worker_retry_backoff_seconds * (2 ** (attempt - 1)))

                if not succeeded:
                    error_text = str(last_error) if last_error else "Unknown ingestion failure"
                    logger.error(
                        "Permanent failure indexing document %s (tenant %s); routing to DLQ: %s",
                        message.document_id,
                        message.tenant_id,
                        error_text,
                    )
                    try:
                        db.mark_document_failed(message.document_id, message.tenant_id, error_text)
                    except Exception as db_exc:
                        logger.error("Could not mark document %s as Failed: %s", message.document_id, db_exc)

                    DOCUMENTS_INGESTED_TOTAL.labels(status="Failed").inc()
                    _publish_event(
                        channel=channel,
                        exchange=settings.rabbitmq_exchange,
                        routing_key=settings.rabbitmq_failed_routing_key,
                        payload={
                            "eventId": str(uuid.uuid4()),
                            "correlationId": message.correlation_id,
                            "occurredAt": datetime.now(timezone.utc).isoformat(),
                            "documentId": message.document_id,
                            "tenantId": message.tenant_id,
                            "errorMessage": error_text[:500],
                        },
                        correlation_id=message.correlation_id,
                    )
                    channel.basic_nack(delivery_tag=method.delivery_tag, requeue=False)

            channel.cancel()
        except Exception as conn_exc:
            if stop_requested:
                break
            logger.warning("RabbitMQ worker connection error: %s. Reconnecting in 5s...", conn_exc)
            time.sleep(5)
        finally:
            if connection and connection.is_open:
                try:
                    connection.close()
                except Exception:
                    pass


if __name__ == "__main__":
    run_worker(get_settings())
    sys.exit(0)
