# A1 — CLAUDE.md ve ARCHITECTURE.md'yi yeni tasarıma bağla (plan)

> **2026-12-26:** ADR-008 değişti, Redis kalıyor ve A2 iptal. Aşağıdaki plan A1 tarihindeki karara göredir.

**Durum:** Onaylandı (S1–S3 önerileriyle), uygulandı. CLAUDE.md ve ARCHITECTURE.md güncellendi.
**Kaynak:** [05 §3](../docs/design/05-reconciliation.md#3-kurallar-ve-dokümanlar), [05 §4 A1](../docs/design/05-reconciliation.md#faz-a--zemin-iş-modüllerinden-önce), [04 §10](../docs/design/04-system-design.md#10-5-aşamaya-devredilenler)
**Bitti kriteri (05):** Çatışan kural kalmaz; ARCHITECTURE.md başında yönlendirme notu var; ADR-018 güncel.
**Kapsam sınırı:** Yalnızca doküman. Kod, compose, paket değişmez. Redis'in koddan kalkması A2, Keycloak A5'tir. Bu yüzden CLAUDE.md'deki bazı kurallar "hedef + bugünkü durum" diye yazılır (ör. "Redis yok (ADR-008); kod A2'de temizlenir").

---

## 1. Temel karar: doğruluk kaynağı

- Tek doğruluk kaynağı `docs/design/` olur (01–05 + yeni `competency.md`).
- ARCHITECTURE.md **silinmez**, "tarihçe" olur (05 §3). Neden: K kararlarının gerekçeleri ve 19 PR'ın açıklamaları hâlâ kodu okumak için gerekli.
- 04 §10 "K ve ADR tek kayıtta birleşsin" diyordu; 05 (daha sonra onaylandı) "K'lar tarih olarak kalır" diyor. **05'i uyguluyorum**, ama birleştirme ihtiyacını bir **K → ADR eşleme tablosuyla** karşılıyorum (§3.2). Böylece hangi K'nın hâlâ geçerli, hangisinin bir ADR ile değiştiği tek bakışta görünür.
- Yeni mimari kararlar **04 §7'ye ADR-025, 026…** olarak eklenir. Yeni K numarası verilmez.

## 2. CLAUDE.md değişiklikleri

| # | Bölüm | Bugün | Yeni |
|---|---|---|---|
| C1 | Giriş | "ARCHITECTURE.md tek doğruluk kaynağıdır" | `docs/design/` tek kaynak; okuma sırası 01→05; ARCHITECTURE.md tarihçe ve mevcut kodun açıklaması |
| C2 | Proje özeti | 6 modül + Redis + "MassTransit 8.x" | 03 §4'teki context listesi (Hesap, Filo, Cihaz iletişimi, Bölgeler, Kiralama, Ödeme, Saha operasyonu, Vaka, Veri paylaşımı, Bildirim) + mevzuat profili; Kimlik doğrulama = Keycloak. Kodda bugün olan ad parantezde (`Identity` → Hesap, A5'te yeniden adlandırılır). Redis çıkar |
| C3 | Çalışma şekli 1 | Eski yol haritası, "hedef M1", "M1 bitince dur" | 05 §4'e bağlanır: **sıradaki faz A (A1–A5), sonra B1–B10 (M1)**. Korunanlar: adım = tek PR, adım bitince dur ve özetle, **M1 sonrası duraklama**. Eklenen: "her adımın başında dokunduğu kodun uçtan uca incelemesi proje sahibiyle yapılır" (05 §4) |
| C4 | Çalışma şekli 2 | Sapma → ARCHITECTURE.md "Kararlar" tablosu | Sapma → önce sor; onaylanırsa aynı PR'da 04 §7'ye yeni ADR (bağlam / karar / elenen / bedel) ya da mevcut ADR'nin güncellenmesi |
| C5 | Çalışma şekli 3 | Yeni teknoloji listesi (MQTT, PostGIS, OTel, Testcontainers, k6, K8s, Terraform) | Keycloak/OIDC eklenir |
| C6 | Çalışma şekli 4 | Yetkinlik tablosu ARCHITECTURE.md §1'de | `docs/design/competency.md`; kural aynen kalır (kod + test + doküman) |
| C7 | Mimari kurallar: "Durum değiştiren iletişim yalnızca olayla; public arayüzler sadece okuma" | İstisnasız | **Tek istisna: ADR-006** — Filo'nun tahsis komutları çağıranın transaction'ına katılır; yalnızca Kiralama ve Saha kullanır; mimari testte açıkça izinli. Başka istisna yalnızca yeni ADR ile |
| C8 | Mimari kurallar: "Event yayını yalnızca Outbox" | İstisnasız | İş olayları outbox ile (değişmez). **İstisna: ADR-015** — konum ve batarya olayları cihaz geçidinden outbox'sız, `(epoch, seq)` sürümüyle yayınlanır; tüketici inbox kullanmaz, yalnızca daha yeni sürümü uygular. Kodda B2 ile gelir |
| C9 | Mimari kurallar: "Redis'teki veri türetilmiştir…" | Redis kuralı | "Önbellek yok (ADR-008); ihtiyaç ölçülürse ADR ile eklenir. Doğruluk garantisi veritabanı kısıtıyla sağlanır" |
| C10 | Mimari kurallar (yeni) | — | Mevzuat profili sınırı: [TR] kodu yalnızca profil projesinde (ADR-022). Kurala bugünden yazılır; proje C3'te açılır |
| C11 | C# stili: koordinat | GeoPoint + NTS + SRID 4326 | Eklenir: bölge `geometry(MultiPolygon,4326)`, araç konumu `geography(Point,4326)`, metre isteyen sorgu `geography` ifadesi üzerinden (ADR-023) |
| C12 | HTTP API | — | Uzun işlemler `202 Accepted` + `Location` + durum sorgulama (ADR-014). Kimlik: Keycloak JWT, rol → politika (ADR-009; A5'e kadar bugünkü JWT kodu çalışır) |
| C13 | MQTT / Telemetri | "Topic'ler ARCHITECTURE.md §11'de; değişiklik önce orada" | Hedef kaynak `docs/device-protocol.md` (ADR-017, D2'de yazılır). O zamana kadar ARCHITECTURE.md §11 **bugünkü** protokolün açıklaması; değişiklik önce 04'te ADR ile, sonra §11'de. Eklenen: komutların doğruluk kaynağı geçidin komut tablosu, aracının kuyruğu değil (ADR-004) |
| C14 | Test | "Redis mock'lanmaz"; "§15'teki zor problem testleri" | Redis çıkar, Keycloak girer (ADR-020: sahte kimlik sağlayıcı yazılmaz). Zor problem testleri listesi ADR-020'ye bağlanır; "silinmez/atlanmaz/zayıflatılmaz" kuralı aynen kalır |
| C15 | Paketler ve lisans | "Bağımlılıklar MIT/Apache/BSD" | ADR-021'in iki katmanı: koda bağlanan kütüphaneler MIT/Apache/BSD; ayrı süreç çalışan sunucu/araçlar (PostGIS, RabbitMQ, Keycloak, k6, Terraform) açık/kaynağı açık yeterli |
| C16 | Mesajlaşma | "MassTransit 8.x'te kal" | Bkz. açık soru S2 |
| C17 | Git | Örnek branch `feat/4.3-unlock-timeout` | Örnek `feat/A2-remove-redis`; adım numarası 05 §4'ten. `dev`/`prod` kuralı (K31) aynen kalır |
| C18 | Roadmap modu | `docs/ROADMAP.md`'ye bakıyor | Dosya repoda **yok**. Bölüm kaldırılır (yol haritası artık 05 §4) |

Değişmeyenler (kontrol ettim, tasarımla çatışmıyor): modül referans kuralları, `internal` kuralı, şema/FK kuralı, inbox idempotency, "monolit MQTT'ye bağlanmaz", C# stili (zaman, para, ID, Result), EF/PostgreSQL kuralları, gözlemlenebilirlik, test adlandırma, Shouldly, Conventional Commits.

## 3. ARCHITECTURE.md değişiklikleri (içerik silinmez)

1. **Yönlendirme notu** (başlığın hemen altı): "Bu doküman 2026-12-15'ten itibaren **tarihçedir**. Tasarımın doğruluk kaynağı `docs/design/`. Burada anlatılan, A–B adımları bitene kadar kodun bugünkü hâlidir." "Durum" satırı ve "tek doğruluk kaynağıdır" cümlesi buna göre değişir.
2. **K → ADR eşleme tablosu** (notun altında). Taslak:

   | K | Konu | Yeni tasarımda |
   |---|---|---|
   | K1, K2, K10, K11, K13, K22–K25, K27, K28, K30–K33 | .NET 10, modüler monolit, kod dili, migration, Telemetry olay kopyaları, komut geçidi, GPS toleransı, provizyon, branch, bağlantı havuzu, kilit açma | Geçerli (ADR-001/002/003/004/015 ile uyumlu) |
   | K26 | GBFS bölge içe aktarma | Değişecek: içe aktarma GeoJSON olur (C1) |
   | K3, K4 | Olaylar RabbitMQ'dan, kendi outbox/inbox | Geçerli; ADR-005, ADR-015 (konum olayları istisnası) |
   | K5 | Kiralama orkestrasyonu aggregate'te | Geçerli |
   | K6 | Çift kiralama kısıtı `rentals`'ta | **Değişti → ADR-006** (tahsis Filo'da; B4–B5) |
   | K7 | MassTransit 8.x | Açık → ADR-005, R-08 (S2) |
   | K8, K9 | MediatR/AutoMapper yok, QoS 1 | Geçerli (ADR-021, ADR-004) |
   | K12, K14 | Kendi JWT ve refresh rotasyonu | **Değişti → ADR-009** (A5) |
   | K15 | Başlangıç bölge kontrolü senkron | Geçerli |
   | K16 | Araç kaydı yalnızca seed | Değişecek: FR-FL-01 + roller (A5 sonrası) |
   | K17 | MDS durum makinesi | **Değişti → 03 §3.1** (türetilmiş durum; B4) |
   | K18, K19 | Yetkinlik genişlemesi, kümede izleme | Geçerli; tablo `competency.md`'de |
   | K20 | Redis GEO okuma modeli | **Değişti → ADR-008** (A2) |
   | K21 | Dynamic Security + HMAC ile türetilen şifre | Kısmen → ADR-018 (S1) |
   | K29 | Başlangıç Fleet'ten senkron okuma | **Değişti → ADR-006** (B5) |

   Her satırı yazarken ilgili K'nın tam metnini tekrar okuyup doğrulayacağım; tablo taslaktır.
3. **§1 Yetkinlik hedefleri:** Tablo `docs/design/competency.md`'ye taşınır; §1'de yalnızca bağlantı kalır.
4. **§4, §5, §7, §9, §12 ve §18'in başına** birer satırlık "değişti → …" notu (ör. §12 Redis → ADR-008, A2; §18 Yol haritası → 05 §4). Gövde metinleri olduğu gibi kalır.

## 4. Yeni: `docs/design/competency.md`

- ARCHITECTURE.md §1'deki tablo ve açıklama paragrafı taşınır.
- **Güvenlik** satırı ADR-009'a göre yeniden yazılır: başlık "Güvenlik — kimlik ve yetki"; kanıt listesi: OIDC/PKCE + token doğrulama, rol → politika + `403` testleri, rate limiting + `429`, cihaz kimliği ve ACL (`MqttAclTests` bugünkü kanıt), T.C. kimlik no şifreleme + denetim kaydı, Keycloak realm'inin koda dökülmesi. Adım sütunu yeni numaralarla (A5, B…, C3). Durum: "Kısmen".
- "Adımlar" sütunundaki eski numaralar (0.4, 2.3…) **tarih olarak kalır**; yanına yeni adımlar eklenir. Kanıt sütununda Redis'e dayanan ifadeler ("gerçek Redis konteyneri") olduğu gibi kalır ama "A2'de kalkar" notu düşülür; sahte kanıt bırakmamak için.
- 05 §2.2'deki not eklenir: silinen refresh rotasyonu kodu git geçmişinde (`1659155`).

## 5. 04 ADR-018 güncellemesi

- "5. aşamada seçilir" cümlesi → **seçildi: Mosquitto Dynamic Security eklentisi** (mevcut kod, `DynamicSecurityClient.cs`, K21).
- Parola yöntemi: bkz. S1.
- Cihaz kimliği araç değil cihaz kimliğine bağlanır (B1); iptal (cihaz değişince/hizmetten çıkınca) B1'de eklenir.
- 04 §10'daki "kimlik bilgisinin yüklenmesi" maddesi ve §9 tablosu buna göre işaretlenir.

## 6. Bağlantılı küçük dosyalar (yalnızca yönlendirme)

- `README.md` satır 12 ve 45: mimari → `docs/design/`, yetkinlik → `competency.md`. (Satır 33'teki "Redis GEO" A2'de çıkar.)
- `CONTRIBUTING.md` satır 6, `.github/PULL_REQUEST_TEMPLATE.md` son madde: "ARCHITECTURE.md updated" → "ADR in `docs/design/04` added/updated".
- `.github/dependabot.yml` yorumu: K7 → ADR-021 (S2'ye göre).
- `CHANGELOG.md`: "Unreleased / Docs" altına bir satır.

## 7. Açık sorular (önerimle)

- **S1 — Cihaz parolası.** ADR-018 "rastgele parola, bir kez gösterilir, özeti saklanır" diyor. Kod (K21) parolayı `HMAC(ProvisioningSecret, vehicleId)` ile türetiyor ve hiçbir şey saklamıyor. **Öneri:** ADR-018'deki rastgele parolada kal; kod B1'de değişir (B1 zaten anahtarı `device_id`'ye çeviriyor). Neden: türetilmiş parolada tek bir sır sızarsa bütün cihazların parolası çıkar ve bir cihaz için parola yenilenemez. A1'de ADR-018'e "K21'deki türetme B1'e kadar geçici" notu düşülür.
- **S2 — Taşıma kütüphanesi (ADR-005, R-08).** 04 bu kararı 5. aşamaya bırakmıştı, ama 05 karar vermiyor. MassTransit 8 yamaları "en az 2026 sonuna kadar" planlıydı; bugün 2026-12-15. **Öneri:** A1'de CLAUDE.md'deki "MassTransit 8.x" kuralı aynen kalır, ADR-005'e "karar açık, R-08 ile A3'ün başında verilir" notu düşülür. Outbox/inbox bizde olduğu için değişim yalnızca taşıma katmanını etkiler; A3 (outbox sinyali) zaten o katmana dokunuyor.
- **S3 — Dal.** A1 doküman PR'ı `docs/design-05-reconciliation` dalının üstüne mi yapılsın (tasarım + A1 birlikte `dev`'e), yoksa tasarım dalı önce `dev`'e birleşip A1 `dev`'den mi açılsın? **Öneri:** önce tasarım dalı `dev`'e, sonra `feat/A1-link-docs` `dev`'den (CLAUDE.md "bir PR = bir adım").

## 8. Uygulama sırası (onaydan sonra)

1. [ ] `docs/design/competency.md` (§4)
2. [ ] ARCHITECTURE.md yönlendirme notu + K → ADR tablosu + bölüm notları (§3)
3. [ ] 04 ADR-018 (+ S2'ye göre ADR-005 notu) (§5)
4. [ ] CLAUDE.md (§2, C1–C18)
5. [ ] README / CONTRIBUTING / PR şablonu / dependabot / CHANGELOG (§6)
6. [ ] Kontrol: `grep -n 'Redis\|tek doğruluk\|ARCHITECTURE.md'` CLAUDE.md'de çatışan kural bırakmıyor; tüm göreli bağlantılar çalışıyor; `dotnet build` (doküman değişikliği, yine de çalıştırılır)
7. [ ] Özet: ne yapıldı / neden / hangi dosyalar / **Yetkinlik** (bu adım kod kanıtı üretmez; competency.md'nin taşınması ve Güvenlik satırının yeniden tanımı)
