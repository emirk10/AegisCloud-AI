# AegisCloud AI — MVP Gereksinimleri (`Requirements`)

Bu doküman **AegisCloud AI** PoC platformunun fonksiyonel, fonksiyonel olmayan gereksinimlerini, MVP kapsam sınırlarını ve kabul senaryolarını tanımlar.

---

## 1. Kapsam Sınırları (MVP)

### İlk Sürümde Var (MVP)
- Multi-tenant ve rol bazlı yetkilendirme (`Admin`, `Analyst`, `Viewer`) için JWT kimlik doğrulaması
- Kurumsal doküman yükleme (`PDF`, `Markdown`, `TXT`), MinIO (S3-uyumlu) depolama ve metadata takibi (`Pending → Indexing → Indexed / Failed`)
- RabbitMQ üzerinden asenkron doküman işleme hattı (Retry + Dead Letter Queue + Idempotency)
- **KVKK PII Redaksiyon Katmanı:** Vektörleştirmeden önce `TCKN`, Türk telefon numarası, e-posta, `IBAN` ve kart numarası desenlerinin otomatik maskelenmesi (`[REDACTED_TCKN]` vb.) ve redaksiyon özetinin raporlanması
- `PostgreSQL + pgvector` üzerinde `tenant_id` izolasyonlu vektör indeksleme ve benzerlik araması
- Kaynak gösterimli (citation'lı) RAG sorgu yanıtı + Redis yanıt önbellekleme + audit log
- Pluggable LLM sağlayıcı katmanı (yerel `Ollama` + GPU gerektirmeyen hızlı/deterministik test ve demo modu)
- Hafif tek sayfalık canlı Demo Web UI
- Kubernetes (`kind/k3d`) manifestleri (non-root, probes, limits, **Zero-Trust NetworkPolicy**, **HPA**)
- Cloud-ready **Terraform IaC** modülleri, **Prometheus + Grafana** observability, `k6` yük testi
- Solution Engineer / Architect dokümanları: **HLD, ADR, Sizing & FinOps Analizi, KVKK Güvenlik Matrisi & Delivery Handoff**

### İlk Sürümde Kapsam Dışı
- Çoklu bölge (multi-region) aktif-aktif canlı bulut dağıtımı
- Gerçek kurumsal IdP (Keycloak / Azure AD / LDAP) entegrasyonu *(yerine standart JWT claims mimarisi uygulanır; geçiş yolu Handoff dokümanında açıklanır)*
- Özel LLM fine-tuning / model eğitimi veya OCR (taranmış görüntü PDF'leri)
- Gerçek faturalama (billing) veya müşteri ödeme sistemi

---

## 2. Roller (Aktörler)

| Rol | Temel Yetkiler |
|---|---|
| **Admin** | Kendi tenant'ı için doküman yükleme/silme, RAG sorgulama, PII redaksiyon ve denetim kayıtlarını (`audit-logs`) görüntüleme |
| **Analyst** | Kendi tenant'ı için doküman yükleme, doküman durumunu izleme ve kaynak gösterimli RAG sorgusu çalıştırma |
| **Viewer** | Kendi tenant'ındaki indekslenmiş dokümanları listeleme ve yalnızca salt-okunur RAG sorgusu çalıştırma |

---

## 3. Fonksiyonel Gereksinimler

### `FR-01` Kimlik Doğrulama, RBAC ve Multi-Tenant İzolasyon
- İstemciler geçerli JWT token ile erişir; token içinde `sub` (`user_id`), `tenant_id` ve `role` claim'leri bulunur.
- `tenant_id` hiçbir zaman istemci isteğinin gövdesinden güvenilir kaynak olarak kabul edilmez; yalnızca doğrulanmış JWT bağlamından alınır.
- Bir tenant'ın kullanıcısı başka bir tenant'ın dokümanlarını listeleyemez, vektör aramasında göremez veya denetim loglarına erişemez.

### `FR-02` Doküman Yükleme ve Yaşam Döngüsü (`Control Plane API`)
- `Admin` ve `Analyst` rolleri boyut/uzantı kontrolünden geçen (`PDF`, `MD`, `TXT`, maks. `10 MB`) dokümanları yükleyebilir.
- Ham dosya MinIO'da `tenants/{tenantId}/{documentId}/{fileName}` anahtarıyla saklanır; PostgreSQL'de `Pending` durumunda metadata kaydı oluşturulur.
- Yükleme başarılı olduğunda RabbitMQ'ya `DocumentUploaded` event'i yayınlanır.

### `FR-03` Asenkron Ingestion ve KVKK PII Redaksiyonu (`AI Engine`)
- Ingestion Worker `DocumentUploaded` olayını dinler, aynı mesaj tekrar gelirse idempotent biçimde işler.
- Doküman metni çıkarılır ve **embedding oluşturulmadan önce** PII Redactor katmanından geçirilir (`TCKN`, GSM/telefon, e-posta, `IBAN`, kredi kartı maskelenir).
- Maskelenmiş metin parçalara (`chunk`) ayrılır, embedding vektörleri üretilir ve `pgvector` tablosuna `tenant_id` + `document_id` + `page/chunk_index` metadata'sı ile yazılır.
- İşlem sonunda `DocumentIndexed` (maskelenen PII kategorisi ve adet özetiyle birlikte) veya kalıcı hatada `DocumentIndexingFailed` + DLQ yönlendirmesi yapılır.

### `FR-04` Kaynak Gösterimli RAG Sorgusu ve Önbellek
- Kullanıcı doğal dilde soru sorduğunda önce Redis cache (`rag:{tenantId}:{normalizedQueryHash}`) kontrol edilir.
- Cache miss durumunda `.NET Control Plane`, iç servis anahtarıyla Python RAG servisini çağırır.
- Python RAG servisi **yalnızca ilgili `tenant_id`** kapsamındaki en yakın chunk'ları getirir, prompt-injection kalıplarını filtreler ve yanıtla birlikte kaynak doküman/chunk referanslarını (`citations`) döndürür.
- Her sorgu `audit_logs` tablosuna (kullanıcı, tenant, latency, cache hit durumu, dönen kaynak ID'leri — ham hassas veri olmadan) kaydedilir.

---

## 4. Fonksiyonel Olmayan Gereksinimler

- **`NFR-01` Veri Egemenliği & Güvenlik:** Ham doküman veya PII verisi harici üçüncü parti LLM API'lerine çıkmaz; tüm bileşenler yerel/özel bulut (sovereign cloud) içinde çalışır.
- **`NFR-02` Zero-Trust Ağ İzolasyonu:** Kubernetes ortamında `NetworkPolicy` ile veri depolarına (`PostgreSQL`, `MinIO`, `Redis`, `RabbitMQ`) ve `AI Engine`'e yalnızca yetkili pod'lar erişebilir.
- **`NFR-03` Ölçeklenebilirlik ve Performans:** Control Plane API Kubernetes HPA ile CPU eşiğinde otomatik ölçeklenir; cache hit sorgularında hedef `p95 < 50 ms`, cache miss RAG sorgularında (deterministic/local modda) hedef `p95 < 800 ms` olarak `k6` ile ölçülür.
- **`NFR-04` Dayanıklılık:** Asenkron ingestion hattında geçici hatalar üstel bekleme (retry) ile yeniden denenir; işlenemeyen mesajlar Dead Letter Queue'ya (DLQ) alınır.
- **`NFR-05` Gözlemlenebilirlik:** Tüm HTTP/RAG istekleri Correlation ID ve OpenTelemetry/Prometheus metrikleriyle izlenir; Grafana panelinde görünür.
- **`NFR-06` Taşınabilirlik & IaC:** Tüm sistem local'de tek komutla `Docker Compose` veya `kind` üzerinde çalışır; hedef bulut altyapısı `Terraform` modülleriyle kod olarak tanımlıdır.

---

## 5. MVP Kabul Senaryoları
1. **KVKK PII Koruma Senaryosu:** İçinde örnek `TCKN`, telefon ve `IBAN` bulunan bir kurumsal PDF yüklendiğinde doküman `Indexed` olmalı, PII redaksiyon raporu maskelenen adetleri göstermeli ve vektör/RAG yanıtında ham PII asla görünmemelidir.
2. **Tenant İzolasyon Senaryosu:** `Tenant-A` altında yüklenen gizli bir politika dokümanı hakkında `Tenant-B` token'ı ile sorgu atıldığında ilgili dokümandan hiçbir chunk veya bilgi sızmamalıdır.
3. **Cache & Observability Senaryosu:** Aynı soru ikinci kez sorulduğunda Redis cache hit ile çok düşük gecikmeyle dönmeli ve Prometheus/Grafana metriklerinde cache hit artışı gözlenmelidir.
4. **Kubernetes & Yük Senaryosu:** Local `kind/k3d` cluster üzerinde `k6` yük testi çalıştırıldığında servisler hata vermeden yanıt dönmeli, pod health probe'ları yeşil kalmalı ve HPA metrikleri doğrulanmalıdır.
