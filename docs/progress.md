# AegisCloud AI — İlerleme Durumu

> Bu dosya **AegisCloud AI** projesinin güncel ilerleme durumunu ve sıradaki teknik hedeflerini takip eder.

## Mevcut Aşama
- **Tamamlanan Son Aşama:** Aşama 2 — Python AI & Data Ingestion Engine (KVKK PII Redaksiyon, `pgvector`, RabbitMQ Worker, Internal RAG API)
- **Sıradaki Aktif Aşama:** Aşama 3 — Uçtan uca `.NET ↔ Redis ↔ Python` RAG entegrasyonu, `DocumentIndexed` tüketici ve canlı Demo Web UI
- **Durum:** Aşama 1 (`.NET 8` Control Plane API + Docker Compose) ve Aşama 2 (`Python` Ingestion Worker + KVKK PII Redactor + `pgvector` + `/internal/rag/query`, `12/12` `pytest`, canlı E2E KVKK redaksiyon ve tenant izolasyon doğrulaması) tamamlanarak `main` branch'ine alındı.

---

## Aşama Takip Panosu

- [x] **Aşama 0:** Mimari temel (`context.md`, `requirements.md`, `hld-architecture.md`, İlk 4 ADR, FinOps & Güvenlik şablonları)
- [x] **Aşama 1:** `docker-compose.yml` (`pgvector`, `MinIO`, `Redis`, `RabbitMQ`) + `.NET 8` Control Plane API (JWT/RBAC, Multi-Tenant, Upload, Audit Log, RabbitMQ publish, `15/15` `xUnit`, canlı smoke test)
- [x] **Aşama 2:** `Python` AI/Data Engine (RabbitMQ consumer + DLQ, PDF/MD/TXT parse, **KVKK PII Redaksiyon**, chunking, 384-dim `pgvector` kayıt, `/internal/rag/query`, prompt-injection guard, `12/12` `pytest`, canlı E2E doğrulama)
- [ ] **Aşama 3:** Uçtan uca `.NET ↔ Redis ↔ Python` RAG entegrasyonu (`POST /api/query` + `X-Cache: HIT/MISS`), `DocumentIndexed` tüketici (`audit_logs` + cache invalidation) ve tek sayfalık canlı Demo Web UI
- [ ] **Aşama 4:** `infra/k8s/` manifestleri (non-root, probes, limits, **Zero-Trust NetworkPolicy**, **HPA**) ve `kind/k3d` canlı cluster doğrulaması
- [ ] **Aşama 5:** `infra/terraform/` cloud-ready IaC modülleri + Prometheus/Grafana observability + `k6` yük testi ve p95 ölçüm raporu
- [ ] **Aşama 6:** Gerçek ölçümlerle `sizing-and-finops.md` ve `security-and-handoff.md` tamamlama, GitHub Actions CI, final `README.md`

---

## Sıradaki Hedef (Aşama 3)
1. `feat/rag-integration-ui` branch'inde `.NET Control Plane API`'ye `POST /api/query` (Redis `rag:{tenantId}:{hash}` önbellek, `X-Cache: HIT/MISS`, `X-Internal-Api-Key` ile Python `ai-rag-service` çağrısı, `RAG_QUERY` audit log ve Prometheus cache hit/miss metrikleri) eklemek.
2. `.NET` tarafında `DocumentIndexed` / `DocumentIndexingFailed` RabbitMQ background consumer ile otomatik `audit_logs` yazımı + tenant cache invalidation sağlamak.
3. `.NET` API üzerinde servis edilen (veya hafif statik) tek sayfalık canlı Demo Web UI (Tenant/Rol JWT seçici, Doküman Yükleme & KVKK PII Redaksiyon Özeti tablosu, Citation'lı RAG Sorgu ekranı ve Admin Audit Log görüntüleyici) + `xUnit` testleri ve canlı Docker Compose doğrulamasını tamamlamak.
