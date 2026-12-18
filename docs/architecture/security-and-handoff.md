# AegisCloud AI — KVKK Güvenlik Matrisi & Delivery Handoff Runbook

> **Durum:** Taslak şablon *(Aşama 4 Kubernetes NetworkPolicy ve Aşama 5 Terraform modülleri tamamlandığında doğrulama çıktılarıyla güncellenecektir.)*

Bu doküman, kurumsal müşterilere sunulan bir PoC çözümünün **güvenlik / KVKK uyumluluğunu** ve satış/tasarım sonrası **uygulama (Delivery) ekiplerine devir** adımlarını tanımlar.

---

## 1. KVKK ve Veri Güvenliği Kontrol Matrisi

| Güvenlik Alanı | Tehdit / Risk | AegisCloud AI Kontrolü (PoC) | Production (Delivery) Hedefi |
|---|---|---|---|
| **Veri Egemenliği** | Hassas verinin yurt dışı LLM API'lerine sızması | Tüm pipeline local/özel bulutta; harici LLM çağrısı yok | Türkiye bölgesi Sovereign Cloud / özel GPU havuzu |
| **KVKK PII Koruma** | Vektör veritabanında ham `TCKN`, telefon, `IBAN` kalması | Ingestion öncesi otomatik PII Redactor + redaksiyon sayacı | Regex + Türkçe NER modeli hibrit maskeleme + DLP |
| **Multi-Tenant İzolasyon** | Tenant-A dokümanının Tenant-B sorgusunda dönmesi | JWT `tenant_id` zorunluluğu + SQL `WHERE tenant_id = ?` + birim testi | PostgreSQL Row-Level Security (RLS) + ayrı KMS anahtarları |
| **Ağ Güvenliği (Zero-Trust)** | Veri depolarına veya AI servisine dışarıdan doğrudan erişim | Kubernetes `NetworkPolicy` (default deny + explicit allow) | Private Subnets + mTLS (Service Mesh / Cilium) + WAF |
| **Kimlik & Yetki (IAM/RBAC)** | Yetkisiz doküman yükleme veya audit log erişimi | JWT + rol politikaları (`Admin`, `Analyst`, `Viewer`) | Kurumsal IdP (OIDC / SAML2 / Keycloak / Entra ID) |
| **Konteyner Sertleştirme** | Root yetkili konteyner kaçışı (privilege escalation) | Non-root user, read-only rootfs, minimal imaj, resource limits | İmaj imzalama (Cosign) + CI'da Trivy zafiyet taraması |
| **Gizli Anahtar Yönetimi** | Secret'ların Git'e veya koda sızması | `.env.example` şablonu, K8s Secret | Vault / Cloud KMS + External Secrets Operator + otomatik rotasyon |
| **Denetlenebilirlik (Audit)** | Kim hangi dokümanı yükledi / sorguladı bilinmemesi | `audit_logs` tablosu (PII'sız metadata + latency + citations) | Merkezi SIEM (Elastic / Splunk) aktarımı ve değiştirilemez log arşivleme |

---

## 2. Delivery Handoff (PoC → Production Geçiş Rehberi)

Satış öncesi PoC onaylandığında uygulayıcı (Delivery) ekibin devralacağı standart adımlar:

1. **Altyapı Kurulumu (IaC):** `infra/terraform/` altındaki modüller hedef ortam değişkenleriyle (`dev`, `staging`, `prod` `tfvars`) `plan` ve `apply` edilir; state dosyası kilitli uzak backend'de tutulur.
2. **Kimlik Entegrasyonu:** PoC demo token üreticisi devre dışı bırakılır; `.NET Control Plane` kurumsal OIDC/JWT sağlayıcısının `Authority` ve `JWKS` adresine bağlanır.
3. **Veritabanı Sertleştirme:** `PostgreSQL` üzerinde TLS zorunlu kılınır, günlük otomatik snapshot + Point-in-Time Recovery (PITR) açılır ve `document_chunks` tablosunda `RLS` etkinleştirilir.
4. **LLM Sağlayıcı Geçişi:** `LLM_PROVIDER` ortam değişkeni `deterministic/ollama` yerine özel GPU node pool üzerindeki `vLLM` uç noktasına yönlendirilir.
5. **Gözlemlenebilirlik & Alarm (SLO/SLA):** `infra/observability/` altındaki Grafana panoları içeri aktarılır; `5xx > %1`, `RAG p95 > 2s`, `RabbitMQ DLQ > 0` için PagerDuty/Slack alarmları tanımlanır.
6. **Kabul Testleri:** `tests/load/` altındaki `k6` senaryoları staging ortamında hedef Peak RPS ile koşturulup sign-off alınır.
