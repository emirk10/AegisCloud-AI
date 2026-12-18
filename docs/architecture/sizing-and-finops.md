# AegisCloud AI — Kapasite Planlama (Sizing) & FinOps Maliyet Analizi

> **Durum:** Taslak şablon *(Aşama 5 `k6` yük testi ve Kubernetes kaynak ölçümleri tamamlandığında gerçek benchmark verileriyle güncellenecektir.)*

Bu doküman, bir **Cloud Solution Engineer / Architect** gözüyle AegisCloud AI platformunun üç farklı kurumsal ölçekte (`100`, `1.000`, `10.000` aktif kullanıcı) compute, bellek, depolama, network kapasite planlamasını ve maliyet optimizasyonu (FinOps) stratejilerini tanımlar.

---

## 1. Varsayımlar ve İş Yükü Profili

| Parametre | Küçük Kurum (`100` Kullanıcı) | Orta Ölçek (`1.000` Kullanıcı) | Büyük Kurumsal (`10.000` Kullanıcı) |
|---|---|---|---|
| Günlük Aktif Kullanıcı (DAU) | 60 | 500 | 4.000 |
| Günlük Toplam RAG Sorgusu | 600 | 6.000 | 50.000 |
| Pik Anlık İstek (Peak RPS) | 1–2 RPS | 10–15 RPS | 80–120 RPS |
| Yüklenen Doküman Hacmi (Toplam) | 1.000 doküman (~2 GB) | 20.000 doküman (~40 GB) | 250.000 doküman (~500 GB) |
| Tahmini Chunk / Vektör Sayısı (`384-dim`) | ~50.000 vektör | ~1.000.000 vektör | ~12.500.000 vektör |
| Hedef Redis Cache Hit Oranı | %30 | %40 | %50 |

---

## 2. Bileşen Bazlı Kapasite Planlaması (Sizing)

| Katman | `100` Kullanıcı | `1.000` Kullanıcı | `10.000` Kullanıcı |
|---|---|---|---|
| **Control Plane (.NET)** | 2 pod (`0.5 vCPU`, `512 MB`) | 3–6 pod HPA (`1 vCPU`, `1 GB`) | 6–16 pod HPA (`2 vCPU`, `2 GB`) |
| **RAG Query Service (Python)** | 2 pod (`1 vCPU`, `1 GB`) | 4–8 pod HPA (`2 vCPU`, `2 GB`) | 8–20 pod HPA (`2 vCPU`, `4 GB`) |
| **Ingestion Worker (Python)** | 1 pod (`1 vCPU`, `2 GB`) | 2–4 pod (Kuyruk bazlı ölçek) | 4–10 pod (Batch + Spot/Preemptible) |
| **PostgreSQL + `pgvector`** | `2 vCPU`, `8 GB RAM`, `50 GB SSD` | `4 vCPU`, `16 GB RAM`, `200 GB SSD` (HA) | `8–16 vCPU`, `64 GB RAM`, `1 TB SSD` + Read Replica |
| **MinIO / Object Storage** | `20 GB` (Versioning + Lifecycle) | `200 GB` | `2 TB` (Hot → Cold Tiering) |
| **Redis Cache** | `1 GB` Single/HA | `4 GB` HA | `16 GB` Cluster |
| **LLM Inference (Sovereign)** | CPU / Paylaşımlı küçük GPU | 1× L4 / A10G GPU (`vLLM`) | 2–4× A100 / L40S GPU (`vLLM` + Autoscaling) |

---

## 3. FinOps Maliyet Optimizasyonu Stratejileri

1. **Redis Sorgu Önbellekleme (Semantic/Exact Cache):** Sık sorulan kurumsal politika sorularında `%40–50` cache hit oranı ile GPU inference maliyetinde doğrudan **%40+** tasarruf.
2. **Asenkron Ingestion + Kuyruk Tabanlı Ölçekleme:** Doküman yükleme piklerinde API'yi büyütmek yerine yalnızca `Ingestion Worker` pod'larını RabbitMQ kuyruk derinliğine göre ölçeklemek (veya Spot/Preemptible node'larda çalıştırmak).
3. **Veri Yaşam Döngüsü (Storage Tiering):** `90` günden eski ham dokümanların Object Storage üzerinde Cold/Archive katmanına taşınması.
4. **CPU vs GPU Ayrımı:** Embedding ve PII maskeleme gibi daha hafif işlemlerin CPU havuzunda tutulması; pahalı GPU düğümlerinin yalnızca LLM yanıt üretimine ayrılması.
5. **Sağ Boyutlandırma (Rightsizing):** Kubernetes `requests/limits` değerlerinin tahmine göre değil `k6` + Prometheus p95 ölçümlerine göre ayarlanması.

---

## 4. Benchmark Sonuçları (`k6` & Prometheus) *(Aşama 5'te Doldurulacak)*

| Senaryo | Eşzamanlı Kullanıcı (VU) | Ortalama Latency | p95 Latency | Hata Oranı | HPA Pod Sayısı |
|---|---|---|---|---|---|
| Cache Hit Sorgu | *TBD* | *TBD* | *TBD* | *TBD* | *TBD* |
| Cache Miss RAG Sorgu | *TBD* | *TBD* | *TBD* | *TBD* | *TBD* |
| Doküman Upload + Ingestion | *TBD* | *TBD* | *TBD* | *TBD* | *TBD* |
