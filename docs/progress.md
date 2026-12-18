# AegisCloud AI — İlerleme Durumu

> Bu dosya **AegisCloud AI** projesinin güncel ilerleme durumunu ve sıradaki teknik hedeflerini takip eder.

## Mevcut Aşama
- **Tamamlanan Son Aşama:** Aşama 1 — Control Plane API (`.NET 8`) & Yerel Altyapı (`Docker Compose`)
- **Sıradaki Aktif Aşama:** Aşama 2 — Python AI & Data Ingestion Engine (RabbitMQ consumer, KVKK PII Redaksiyon, chunking, `pgvector`, `/internal/rag/query`, `pytest`)
- **Durum:** Yerel Docker Compose altyapısı (`PostgreSQL + pgvector`, `Chainguard MinIO`, `Redis`, `RabbitMQ`), `.NET 8` Control Plane API (`JWT/RBAC`, multi-tenant izolasyon, MinIO upload, audit log, RabbitMQ publish + DLQ, OpenTelemetry `/metrics`, non-root `Dockerfile`), `15/15` yeşil `xUnit` testi ve canlı uçtan uca smoke test tamamlanarak `main` branch'ine alındı.

---

## Aşama Takip Panosu

- [x] **Aşama 0:** Mimari temel (`context.md`, `requirements.md`, `hld-architecture.md`, İlk 4 ADR, FinOps & Güvenlik şablonları)
- [x] **Aşama 1:** `docker-compose.yml` (`pgvector`, `MinIO`, `Redis`, `RabbitMQ`) + `.NET 8` Control Plane API (JWT/RBAC, Multi-Tenant, Upload, Audit Log, RabbitMQ publish, `xUnit`, canlı smoke test)
- [ ] **Aşama 2:** `Python` AI/Data Engine (RabbitMQ consumer, PDF/MD parse, **KVKK PII Redaksiyon**, chunking, `pgvector` kayıt, `/internal/rag/query`, `pytest`)
- [ ] **Aşama 3:** Uçtan uca `.NET ↔ Redis ↔ Python` RAG entegrasyonu, `DocumentIndexed` tüketici ve tek sayfalık canlı Demo Web UI
- [ ] **Aşama 4:** `infra/k8s/` manifestleri (non-root, probes, limits, **Zero-Trust NetworkPolicy**, **HPA**) ve `kind/k3d` canlı cluster doğrulaması
- [ ] **Aşama 5:** `infra/terraform/` cloud-ready IaC modülleri + Prometheus/Grafana observability + `k6` yük testi ve p95 ölçüm raporu
- [ ] **Aşama 6:** Gerçek ölçümlerle `sizing-and-finops.md` ve `security-and-handoff.md` tamamlama, GitHub Actions CI, final `README.md`

---

## Sıradaki Hedef (Aşama 2)
1. `feat/ai-data-engine` branch'inde `src/AiEngine/` altında Python `FastAPI` + Ingestion Worker iskeletini ve `tests/ai_engine/` `pytest` yapısını kurmak.
2. **KVKK PII Redactor** katmanını (`TCKN` checksum doğrulamalı, Türk GSM/telefon, e-posta, `IBAN`, kredi kartı maskeleme + kategori sayaçları), PDF/MD/TXT parser + chunking + embedding + `pgvector` yazımını ve idempotent RabbitMQ tüketimini (`DocumentUploaded` → `DocumentIndexed` / `DocumentIndexingFailed` + DLQ) geliştirmek.
3. İç ağa özel `POST /internal/rag/query` (zorunlu `X-Internal-Api-Key` + `WHERE tenant_id = %s` vektör araması + prompt-injection koruması + citations + pluggable `Deterministic`/`Ollama` LLM) uç noktasını `pytest` ve canlı Docker Compose doğrulamasıyla tamamlamak.
