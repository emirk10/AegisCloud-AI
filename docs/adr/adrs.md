# AegisCloud AI — Architecture Decision Records (ADR)

Bu doküman, **AegisCloud AI** mimarisinde alınan temel teknik ve çözüm mühendisliği kararlarını, değerlendirilen alternatifleri ve sonuçlarını (trade-off) kayıt altına alır.

---

## ADR-001: Hibrit Uygulama Mimarisi (.NET Control Plane + Python AI/Data Engine)

- **Tarih:** 2026-12-18
- **Durum:** Kabul Edildi

### Bağlam (Problem Nedir?)
Kurumsal bir bulut & GenAI platformu hem güçlü API/RBAC/multi-tenant/audit yönetimi hem de doküman ayrıştırma, PII redaksiyonu ve vektör embedding işleme gerektirir. Tek dil yerine her katmanın güçlü olduğu teknoloji seçilmelidir.

### Değerlendirilen Alternatifler
- **Seçenek A (Yalnızca .NET):** API ve kurumsal güvenlikte çok güçlüdür ancak PDF/NLP/embedding ekosisteminde Python kadar olgun ve hızlı PoC imkânı sunmaz.
- **Seçenek B (Yalnızca Python/FastAPI):** AI pipeline'ı hızlıdır ancak büyük kurumsal yapılarda sık görülen polyglot servis sınırları (Control Plane vs Data/AI Plane ayrımı) tek süreçte bulanıklaşır.
- **Seçenek C (Hibrit — .NET Control Plane + Python AI/Data Engine):** Dış API, JWT/RBAC, multi-tenancy, cache ve audit sorumluluğu `.NET 8`'de; doküman parse, KVKK PII maskeleme, embedding ve RAG motoru `Python`'da konumlanır.

### Karar ve Gerekçe
**Seçenek C (Hibrit)** seçilmiştir.
- Gerçek kurumsal bulut mimarilerindeki **Control Plane vs AI/Data Plane** ayrımını net şekilde gösterir.
- İki servis yalnızca açık tanımlı kontratlarla (RabbitMQ event + iç HTTP API) haberleşir; teknoloji bağımsızlığı ve bağımsız ölçekleme (CPU ağırlıklı API vs bellek/GPU ağırlıklı AI Worker) sağlar.

### Sonuçlar / Maliyetler (Trade-off'lar)
- İki farklı runtime (`.NET` ve `Python`) için ayrı Dockerfile, test suite (`xUnit` + `pytest`) ve CI adımları yönetilmesi gerekir.
- Servis sayısı 2 uygulama bileşeniyle sınırlandırılarak operasyonel yük kontrol altında tutulur.

---

## ADR-002: Vektörleştirme Öncesi KVKK PII Redaksiyon Hattı (Sovereign-First)

- **Tarih:** 2026-12-18
- **Durum:** Kabul Edildi

### Bağlam (Problem Nedir?)
Kurumsal dokümanlar (sözleşmeler, müşteri kayıtları, İK politikaları) yüksek oranda kişisel veri (`TCKN`, telefon, e-posta, `IBAN`) içerir. Bu verilerin ham haliyle vektör veritabanına yazılması veya harici LLM API'lerine gönderilmesi KVKK ve veri egemenliği açısından kabul edilemez bir risk oluşturur.

### Değerlendirilen Alternatifler
- **Seçenek A (Sorgu Anında Çıktı Filtreleme):** PII vektör veritabanında ham olarak saklanır, yalnızca LLM cevabında gizlenmeye çalışılır. Veri tabanı sızıntısında ham kişisel veri açıkta kalır.
- **Seçenek B (Harici Ticari LLM API'ye Doğrudan Gönderim):** Kurulum basittir ancak veri ülke/kurum sınırları dışına çıkar (veri egemenliği ihlali).
- **Seçenek C (Ingestion Sırasında PII Maskeleme + Yerel/Sovereign Altyapı):** Doküman metni embedding ve `pgvector` yazımından **önce** maskelenir; LLM katmanı yerel (`Ollama`) veya özel bulut GPU düğümünde çalışacak şekilde soyutlanır.

### Karar ve Gerekçe
**Seçenek C** seçilmiştir.
- "Privacy by Design" yaklaşımıyla vektör indeksi ve LLM bağlamı hiçbir zaman ham PII görmez.
- Ham doküman yalnızca yetkili arşiv (MinIO, tenant prefix + encryption) içinde kalır; ne kadar PII'nin maskelendiği audit/rapor olarak izlenir.

### Sonuçlar / Maliyetler (Trade-off'lar)
- Kural tabanlı (regex + doğrulama algoritmalı, örn. TCKN checksum) PII tespiti hızlı ve deterministiktir; ancak bağlamsal kişisel veriler (kişi adları vb.) için üretim ortamında ek NER modeli (örn. Türkçe NER) gerektirir (bu fark Handoff dokümanında açıkça belirtilir).

---

## ADR-003: Vektör Deposu Olarak PostgreSQL + `pgvector`

- **Tarih:** 2026-12-18
- **Durum:** Kabul Edildi

### Bağlam (Problem Nedir?)
Hem ilişkisel metadata/tenant/audit verileri hem de chunk embedding vektörleri saklanmalıdır. Ayrı bir özel vektör veritabanı (Qdrant, Milvus, Pinecone) eklemek mi, yoksa PostgreSQL `pgvector` eklentisini kullanmak mı daha doğrudur?

### Değerlendirilen Alternatifler
- **Seçenek A (Ayrı Özel Vektör DB — Qdrant / Milvus):** Yüz milyonlarca vektörde yüksek performans sunar; ancak ek veritabanı kümesi, yedekleme, güvenlik politikası ve senkronizasyon maliyeti doğurur.
- **Seçenek B (PostgreSQL + `pgvector`):** Tek bir ilişkisel motor üzerinde `ACID` tutarlılık, `tenant_id` bazlı güvenli filtreleme (`HNSW` / `IVFFlat` indeks) ve düşük operasyonel maliyet sunar.

### Karar ve Gerekçe
**Seçenek B (`PostgreSQL + pgvector`)** seçilmiştir.
- Kurumsal MVP ve orta ölçekli senaryolarda (milyonlarca chunk seviyesine kadar) operasyonel sadelik ve FinOps maliyeti açısından açık üstünlük sağlar.
- `tenant_id` filtresi ve metadata tutarlılığı tek veritabanında garanti edilir; gelecekte 50M+ vektör ölçeğine geçilirse vektör katmanı arayüzü üzerinden özel vektör DB'ye ayrıştırılabilir.

### Sonuçlar / Maliyetler (Trade-off'lar)
- Çok yüksek boyutlu/hacimli vektör aramalarında RAM ve indeks boyutu dikkatle planlanmalıdır (Sizing dokümanında hesaplanacaktır).

---

## ADR-004: Local-First Kubernetes (`kind/k3d`) + Bulut-Hazır Terraform IaC

- **Tarih:** 2026-12-18
- **Durum:** Kabul Edildi

### Bağlam (Problem Nedir?)
Projenin hem gerçek Kubernetes (HPA, NetworkPolicy, probes) ve Terraform IaC yetkinliğini göstermesi hem de 0 TL bulut maliyetiyle herkes tarafından deterministik olarak ayağa kaldırılabilmesi gerekir.

### Değerlendirilen Alternatifler
- **Seçenek A (Yalnızca Canlı AWS/Azure Deploy):** Ücretsiz katman/kredi tükendiğinde veya kaynaklar kapatıldığında demo çalışmaz hale gelir; beklenmedik maliyet riski taşır.
- **Seçenek B (Yalnızca Docker Compose):** Hızlıdır ama Cloud Solution Engineer/Architect rollerinin çekirdeği olan Kubernetes (NetworkPolicy, HPA) ve Terraform IaC yetkinliğini kanıtlamaz.
- **Seçenek C (Local-First Kubernetes + Cloud-Ready Terraform Modülleri):** Çalışan PoC `Docker Compose` ve local `kind/k3d` Kubernetes cluster'ında %100 tekrarlanabilir biçimde çalışır; hedef üretim bulut altyapısı ise CI'da `terraform validate` ile doğrulanan modüler Terraform kodlarıyla tanımlanır.

### Karar ve Gerekçe
**Seçenek C** seçilmiştir.
- Hem sıfır maliyetle her zaman çalışan canlı demo sağlar hem de gerçek Kubernetes güvenlik/ölçekleme manifestleri ile üretime hazır Terraform IaC blueprint'ini bir arada sunar.

### Sonuçlar / Maliyetler (Trade-off'lar)
- Terraform modülleri canlı bulut hesabında `apply` edilmeyeceğinden, modül söz dizimi ve plan bütünlüğü `terraform fmt -check` ve `terraform validate` (CI pipeline içinde) ile doğrulanır; canlı deploy adımları Handoff dokümanında verilir.
