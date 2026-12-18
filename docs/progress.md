# AegisCloud AI — İlerleme Durumu

> Bu dosya **AegisCloud AI** projesinin güncel ilerleme durumunu ve sıradaki teknik hedeflerini takip eder.

## Mevcut Aşama
- **Tamamlanan Son Aşama:** Aşama 0 — Tasarım & Mimari Temel
- **Sıradaki Aktif Aşama:** Aşama 1 — Control Plane API (`.NET 8`) & Yerel Altyapı (`Docker Compose`)
- **Durum:** HLD mimarisi, MVP gereksinimleri, ilk 4 ADR ile FinOps ve KVKK/Handoff doküman şablonları tamamlandı.

---

## Aşama Takip Panosu

- [x] **Aşama 0:** Mimari temel (`context.md`, `requirements.md`, `hld-architecture.md`, İlk 4 ADR, FinOps & Güvenlik şablonları)
- [ ] **Aşama 1:** `docker-compose.yml` (`pgvector`, `MinIO`, `Redis`, `RabbitMQ`) + `.NET 8` Control Plane API (JWT/RBAC, Multi-Tenant, Upload, Audit Log, RabbitMQ publish, `xUnit`)
- [ ] **Aşama 2:** `Python` AI/Data Engine (RabbitMQ consumer, PDF/MD parse, **KVKK PII Redaksiyon**, chunking, `pgvector` kayıt, `/internal/rag/query`, `pytest`)
- [ ] **Aşama 3:** Uçtan uca `.NET ↔ Redis ↔ Python` RAG entegrasyonu, `DocumentIndexed` tüketici ve tek sayfalık canlı Demo Web UI
- [ ] **Aşama 4:** `infra/k8s/` manifestleri (non-root, probes, limits, **Zero-Trust NetworkPolicy**, **HPA**) ve `kind/k3d` canlı cluster doğrulaması
- [ ] **Aşama 5:** `infra/terraform/` cloud-ready IaC modülleri + Prometheus/Grafana observability + `k6` yük testi ve p95 ölçüm raporu
- [ ] **Aşama 6:** Gerçek ölçümlerle `sizing-and-finops.md` ve `security-and-handoff.md` tamamlama, GitHub Actions CI, final `README.md`

---

## Sıradaki Hedef (Aşama 1)
1. `feat/control-plane-api` branch'inde `docker-compose.yml` (`pgvector/pgvector:pg16`, `minio/minio`, `redis:7-alpine`, `rabbitmq:3-management`) altyapısını ayağa kaldırıp doğrulamak.
2. `src/ControlPlane/` altında `.NET 8` katman iskeletini (`Domain`, `Application`, `Infrastructure`, `API`) ve `tests/ControlPlane.UnitTests` projesini oluşturmak.
3. `POST /api/auth/token`, `POST /api/documents`, `GET /api/documents` ve `GET /api/audit-logs` uç noktalarını tenant izolasyonu + `xUnit` testleriyle tamamlamak.
