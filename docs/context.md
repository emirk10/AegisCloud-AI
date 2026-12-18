# AegisCloud AI — Kompakt Mimari Haritası

Bu doküman **AegisCloud AI** platformunun bileşen sınırlarını, veri & event akışını, geliştirme yol haritasını ve hedef klasör mimarisini özetler. Detaylı HLD `docs/design/hld-architecture.md`, mimari kararlar `docs/adr/adrs.md` altında yer alır.

---

## 1. Bileşenler ve Veri Sahipliği

| Bileşen | Teknoloji | Sorumluluk | Veri Deposu |
|---|---|---|---|
| **Control Plane API** | `.NET 8 / ASP.NET Core` | JWT/RBAC auth, `tenant_id` izolasyonu, doküman yükleme/listeleme, RAG sorgu orkestrasyonu, audit log, rate limit | PostgreSQL (`tenants`, `documents`, `audit_logs`), MinIO (yazma), Redis (cache) |
| **Ingestion Worker** | `Python 3.11+` | `DocumentUploaded` dinleme, PDF/MD parse, **KVKK PII maskeleme**, chunking, embedding yazma, durum bildirimi | MinIO (okuma), PostgreSQL + `pgvector` (`document_chunks`) |
| **RAG Query Service** | `Python / FastAPI` | Tenant-izole vektör benzerlik araması, prompt-injection savunması, kaynak gösterimli (citation) yanıt üretimi | PostgreSQL + `pgvector` (salt-okunur), LLM Provider (`Ollama` / `Deterministic`) |
| **Demo Web UI** | Hafif Web SPA | Tek ekranda canlı demo: doküman yükleme, PII maskeleme özeti, citation'lı sorgu, gecikme/cache göstergesi | - |
| **Observability** | Prometheus + Grafana + OTel | Metrik toplama (HTTP/RAG latency, PII redaksiyon sayısı, cache hit ratio, RabbitMQ kuyruk derinliği) ve izleme | Prometheus TSDB |

---

## 2. Çekirdek Event ve İletişim Akışı

| Akış | Tür | Üreten / Çağıran | Tüketen / Hedef | Amaç |
|---|---|---|---|---|
| `POST /api/documents` | Sync HTTP + S3 | İstemci → Control Plane | MinIO + PostgreSQL | Ham dokümanı tenant prefix'i ile sakla, metadata kaydı aç (`Pending`) |
| `DocumentUploaded` | Async RabbitMQ | Control Plane API | Ingestion Worker | Asenkron parse, KVKK PII maskeleme ve vektörleştirme başlat |
| `DocumentIndexed` | Async RabbitMQ | Ingestion Worker | Control Plane API | Doküman durumunu `Indexed` yap, PII redaksiyon özetini kaydet |
| `DocumentIndexingFailed` | Async RabbitMQ (+DLQ) | Ingestion Worker | Control Plane API | Hata nedenini kaydet (`Failed`), zehirli mesajı DLQ'ya ayır |
| `POST /api/query` → `POST /internal/rag/query` | Sync HTTP (+Redis Cache) | Control Plane API | RAG Query Service | Tenant-izole vektör arama + kaynak gösterimli yanıt döndür |

---

## 3. 7 Aşamalı Yol Haritası

| Aşama | Kapsam | Çıktı / Doğrulama |
|---|---|---|
| **0. Tasarım & Mimari Temel** | `context.md`, `progress.md`, `requirements.md`, `hld-architecture.md`, İlk 4 ADR, FinOps/Güvenlik şablonları | Kod yazılmadan net kapsam ve mimari temel |
| **1. Control Plane API & Altyapı** | `docker-compose.yml` (`pgvector`, `MinIO`, `Redis`, `RabbitMQ`), `.NET 8` API, JWT/RBAC, Multi-Tenant, Doküman upload + RabbitMQ publish, Audit log | `dotnet test` + canlı upload & MinIO/RabbitMQ doğrulaması |
| **2. Python Ingestion & KVKK PII + RAG** | RabbitMQ consumer (Idempotent + DLQ), PDF/MD parser, **KVKK PII Redactor** (`TCKN`, tel, e-posta, `IBAN`), chunking + `pgvector`, `/internal/rag/query` (pluggable LLM) | `pytest` (PII maskeleme & tenant izolasyonu testleri) |
| **3. Uçtan Uca Entegrasyon, Cache & Demo UI** | `.NET /api/query` ↔ Redis Cache ↔ Python RAG, `DocumentIndexed` status consumer, tek sayfalık canlı Demo Web UI | Uçtan uca senaryo: Yükle → PII Maskele → Sorgula → Citation gör |
| **4. Kubernetes, Zero-Trust & HPA** | `infra/k8s/` (Kustomize), `kind/k3d` kurulum scripti, non-root container, probes, resource limits, **NetworkPolicy**, **HPA** | Local K8s cluster'da çalışan servisler + policy doğrulaması |
| **5. Terraform IaC, Observability & k6** | `infra/terraform/` cloud-ready modüller (`VPC`, `K8s`, `Postgres`, `Object Storage`), Prometheus + Grafana dashboard, `k6` yük testi | `terraform validate`, Grafana ekran görüntüsü, p95 benchmark raporu |
| **6. FinOps, Güvenlik Matrisi & CI/CD** | `sizing-and-finops.md` (100/1K/10K), `security-and-handoff.md`, GitHub Actions CI, final `README.md` + mimari diyagramlar | Tüm CI yeşil, üretime hazır referans mimarisi & dokümantasyon |

---

## 4. Hedef Klasör Yapısı

```text
AegisCloud-AI/
├── README.md
├── docker-compose.yml
├── .env.example
├── .github/workflows/ci.yml
├── docs/
│   ├── context.md
│   ├── progress.md
│   ├── adr/adrs.md
│   ├── design/
│   │   ├── requirements.md
│   │   └── hld-architecture.md
│   └── architecture/
│       ├── sizing-and-finops.md
│       └── security-and-handoff.md
├── src/
│   ├── ControlPlane/                # .NET 8 (API, Application, Domain, Infrastructure)
│   ├── AiEngine/                    # Python 3.11+ (FastAPI RAG service + Ingestion Worker + PII Redactor)
│   └── WebDemo/                     # Hafif canlı demo arayüzü
├── infra/
│   ├── k8s/                         # Kustomize base + local overlay (HPA, NetworkPolicy, Probes)
│   ├── terraform/                   # Cloud-ready IaC modülleri (network, compute/k8s, data, storage)
│   └── observability/               # Prometheus config & Grafana dashboard JSON
├── tests/
│   ├── ControlPlane.UnitTests/      # xUnit (.NET)
│   ├── ai-engine/                   # pytest (PII, chunking, tenant isolation, RAG)
│   └── load/                        # k6 yük testi senaryoları
└── scripts/                         # Tek komutla demo & local K8s kurulum yardımcıları
```
