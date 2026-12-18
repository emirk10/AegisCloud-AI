# AegisCloud AI — High-Level Design (HLD)

Bu doküman, **AegisCloud AI** platformunun yüksek seviyeli sistem mimarisini, Zero-Trust ağ bölgelerini, veri akışlarını ve bileşen entegrasyon kontratlarını tanımlar.

---

## 1. Sistem Mimarisi Diyagramı

```mermaid
flowchart TB
    Client["Client / Demo Web UI"]
    Ingress["Ingress / API Edge (TLS + Rate Limit)"]

    subgraph AppZone["Application Zone (Kubernetes Namespace: aegis-app)"]
        CP["Control Plane API (.NET 8)<br/>JWT/RBAC, Multi-Tenant, Upload, Audit"]
        RAG["RAG Query Service (Python / FastAPI)<br/>Internal Only - Vector Search & Citations"]
        Worker["Ingestion Worker (Python)<br/>Parse + KVKK PII Redactor + Embeddings"]
        LLM["Pluggable LLM Provider<br/>(Local Ollama / Deterministic Mode)"]
    end

    subgraph DataZone["Data & Messaging Zone (Zero-Trust NetworkPolicy)"]
        PG["PostgreSQL 16 + pgvector<br/>Metadata, Audit Logs & Tenant Vectors"]
        MinIO["MinIO (S3 Object Storage)<br/>Raw Tenant Documents"]
        Redis["Redis<br/>Query Cache & Rate Limit"]
        RMQ["RabbitMQ<br/>Ingestion Queue + DLQ"]
    end

    subgraph ObsZone["Observability Zone"]
        Prom["Prometheus"]
        Graf["Grafana Dashboards"]
    end

    Client --> Ingress
    Ingress --> CP
    CP -->|"JWT + Metadata/Audit"| PG
    CP -->|"PutObject (Tenant Prefix)"| MinIO
    CP -->|"Cache Lookup/Write"| Redis
    CP -->|"Publish DocumentUploaded"| RMQ
    CP -->|"Internal HTTP + Service Key"| RAG

    RMQ -->|"Consume DocumentUploaded"| Worker
    Worker -->|"GetObject"| MinIO
    Worker -->|"Masked Chunks + Vectors"| PG
    Worker -->|"Publish DocumentIndexed / Failed"| RMQ

    RAG -->|"Tenant-Filtered Vector Search"| PG
    RAG -->|"Grounded Prompt"| LLM

    Prom -->|"Scrape /metrics"| CP
    Prom -->|"Scrape /metrics"| RAG
    Prom --> Graf
```

---

## 2. Temel Akışlar

### A. Asenkron Doküman Yükleme & KVKK PII Redaksiyon Akışı
1. `Admin` veya `Analyst`, `Authorization: Bearer <JWT>` ile `POST /api/documents` uç noktasına dosya yükler.
2. `.NET Control Plane`, JWT içindeki `tenant_id` claim'ini doğrular; dosya tipini/boyutunu kontrol eder; ham dosyayı MinIO'ya `tenants/{tenantId}/{documentId}/{fileName}` yoluyla yazar.
3. PostgreSQL'de `documents` kaydı `Pending` durumunda açılır ve RabbitMQ'ya `DocumentUploaded` olayı yayınlanır. İstemci beklemeden `202 Accepted` alır.
4. `Python Ingestion Worker` mesajı alır, MinIO'dan dosyayı okur ve metni çıkarır.
5. **KVKK PII Redactor** katmanı metni tarayarak `TCKN`, telefon, e-posta, `IBAN` ve kart numaralarını maskeler (`[REDACTED_TCKN]` vb.) ve kategori bazlı sayaç üretir.
6. Maskelenmiş metin chunk'lara ayrılır, embedding vektörleri hesaplanır ve `pgvector` tablosuna `tenant_id` ile yazılır.
7. Worker, `DocumentIndexed` (redaksiyon özeti ile) olayını yayınlar; Control Plane doküman durumunu `Indexed` olarak günceller ve audit kaydı düşer. Kalıcı hatalarda mesaj DLQ'ya yönlendirilir.

### B. Senkron RAG Sorgu & Önbellek Akışı
1. Kullanıcı `POST /api/query` ile soru gönderir.
2. Control Plane `tenant_id`'yi JWT'den okur ve Redis'te `rag:{tenantId}:{hash}` anahtarını kontrol eder.
3. **Cache Hit:** Önbellekteki kaynak gösterimli yanıt doğrudan döner (`X-Cache: HIT`) ve audit log yazılır.
4. **Cache Miss:** Control Plane, iç servis kimlik doğrulaması (`X-Internal-Api-Key`) ve `tenant_id` ile Python `RAG Query Service`'i çağırır.
5. RAG servisi sorunun embedding'ini alır, `pgvector`'da **zorunlu `WHERE tenant_id = :tenant_id`** filtresiyle en yakın `top_k` chunk'ı getirir.
6. Grounded prompt + prompt-injection korumasıyla yanıt üretilir; kaynak doküman adları ve chunk referansları (`citations`) ile birlikte döner.
7. Control Plane yanıtı kısa TTL ile Redis'e yazar (`X-Cache: MISS`), audit log kaydeder ve istemciye döner.

---

## 3. Zero-Trust Ağ ve Güvenlik Sınırları (Kubernetes)

| Kaynak Pod | Hedef Bileşen | İzin | Gerekçe |
|---|---|---|---|
| `Ingress` | `Control Plane API (.NET)` | İzinli (`8080`) | Tek dış giriş noktası |
| `Ingress` | `RAG Service / Data Zone` | **Engelli (Deny)** | AI servisi ve veri depoları dış ağa kapalıdır |
| `Control Plane API` | `RAG Service`, `PG`, `MinIO`, `Redis`, `RMQ` | İzinli | Orkestrasyon, metadata, cache ve event yayınlama |
| `Ingestion Worker` | `MinIO`, `PG`, `RMQ` | İzinli | Dosya okuma, vektör yazma, kuyruk tüketimi |
| `RAG Service` | `PG`, `LLM Provider` | İzinli | Salt-okunur vektör arama ve inference |
| `Prometheus` | `Control Plane`, `RAG Service` | İzinli (`/metrics`) | Gözlemlenebilirlik metrik toplama |

---

## 4. Cloud-Agnostic / Sovereign Cloud Eşlemesi (Terraform Blueprint)

Local PoC'ta çalışan her bileşen, kurumsal/sovereign bulut veya hyperscaler (AWS / Azure / GCP / Özel Bulut) ortamında birebir karşılığa sahiptir:

| Local PoC Bileşeni | Production Bulut Karşılığı | Terraform Modülü |
|---|---|---|
| `kind / k3d` Kubernetes | Managed Kubernetes (EKS / AKS / GKE / Özel Bulut K8s) | `infra/terraform/modules/kubernetes` |
| `PostgreSQL + pgvector` | Managed PostgreSQL (Private Subnet, Encryption at Rest) | `infra/terraform/modules/database` |
| `MinIO` | S3-Uyumlu Kurumsal Object Storage (KMS + Versioning) | `infra/terraform/modules/storage` |
| `Redis` | Managed Redis (Private Subnet, TLS) | `infra/terraform/modules/cache` |
| `RabbitMQ` | Managed RabbitMQ / Event Broker (HA + DLQ) | `infra/terraform/modules/messaging` |
| `Ollama / Local LLM` | Private GPU Node Pool (vLLM / TGI) | `infra/terraform/modules/ai-nodepool` |
