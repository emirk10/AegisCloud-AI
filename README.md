# AegisCloud AI

**KVKK uyumlu, veri egemenliği odaklı, Cloud-Native Kurumsal GenAI (RAG) Platformu PoC & Referans Mimarisi.**

> Kurumların hassas dokümanlarını üçüncü parti bulutlara ham veri sızdırmadan kendi kontrolündeki bulut/Kubernetes altyapısında PII maskeleme ile indekslemesini, RBAC + multi-tenant izolasyonu altında kaynak gösterimli (citation'lı) GenAI yanıtları üretmesini ve ölçekleme/maliyet/güvenlik kararlarını ölçülebilir biçimde yönetmesini gösteren uçtan uca çözüm mühendisliği (Solution Engineering & Architecture) projesidir.

---

## Mimari Özeti ve Teknoloji Stack'i

- **Control Plane API:** `.NET 8 / ASP.NET Core Web API` (JWT/RBAC, Multi-Tenant, MinIO entegrasyonu, Redis cache, Audit Log, OpenTelemetry)
- **AI & Data Pipeline Service:** `Python 3.11+ / FastAPI + Worker` (PDF/Markdown parse, **KVKK PII Redaksiyon**, chunking, embedding, `pgvector` RAG motoru, pluggable LLM: local `Ollama` / `Deterministic`)
- **Veri & Mesajlaşma:** `PostgreSQL + pgvector` (metadata + vektör indeksi), `MinIO` (S3-uyumlu Object Storage), `Redis` (sorgu cache & rate limiting), `RabbitMQ` (asenkron doküman ingestion, Retry & DLQ)
- **Cloud-Native & Altyapı:** `Docker Compose`, `Kubernetes (kind/k3d)` (Kustomize, HPA, Zero-Trust NetworkPolicy, Probes, non-root), `Terraform` (cloud-ready IaC modülleri)
- **Observability, Test & CI/CD:** `Prometheus`, `Grafana`, `OpenTelemetry`, `k6` yük testi, `xUnit`, `pytest`, `GitHub Actions`

### Bileşen Sorumlulukları

| Bileşen | Teknoloji | Sorumluluk | Veri Deposu |
|---|---|---|---|
| **Control Plane API** | `.NET 8` | Auth (JWT/RBAC), tenant izolasyonu, doküman yükleme, RAG sorgu orkestrasyonu, cache, audit log | PostgreSQL (metadata/audit), MinIO, Redis |
| **Ingestion Worker** | `Python` | `DocumentUploaded` tüketimi, metin çıkarma, **KVKK PII maskeleme**, chunking, embedding | MinIO (okuma), PostgreSQL/`pgvector` (yazma) |
| **RAG Query Service** | `Python / FastAPI` | Tenant-filtreli vektör arama, prompt-injection koruması, kaynak gösterimli (citation) yanıt üretimi | PostgreSQL/`pgvector` (salt-okunur) |
| **Web Demo UI** | `HTML/JS` (veya hafif SPA) | Canlı demo: doküman yükleme, PII maskeleme raporu, citation'lı soru-cevap ve gecikme göstergesi | - |

---

## Dokümantasyon ve Solution Architect / Engineer Çıktıları

- [Mimari Harita & Yol Haritası](docs/context.md) — Bileşen sınırları, event akışı, klasör yapısı ve geliştirme aşamaları
- [İlerleme Durumu](docs/progress.md) — Aktif aşama, tamamlanan görevler ve sıradaki teknik hedefler
- [MVP Gereksinimleri](docs/design/requirements.md) — Kapsam sınırları, aktörler, FR/NFR ve kabul senaryoları
- [High-Level Design (HLD)](docs/design/hld-architecture.md) — Sistem mimarisi, veri/ağ akış diyagramları ve Zero-Trust sınırları
- [Mimari Karar Kayıtları (ADR)](docs/adr/adrs.md) — Teknoloji ve mimari trade-off kararları
- [Kapasite Planlama (Sizing) & FinOps Analizi](docs/architecture/sizing-and-finops.md) — 100 / 1K / 10K kullanıcı kapasite hesabı ve maliyet optimizasyonu
- [KVKK Güvenlik Matrisi & Delivery Handoff](docs/architecture/security-and-handoff.md) — Veri güvenliği kontrolleri ve PoC → Production geçiş rehberi

---

## Hızlı Başlangıç *(Aşama 1 sonrası aktifleşecek)*

```bash
cp .env.example .env
docker compose up -d --build
```
