# 05 — Mevcut kodla karşılaştırma ve yeni yol haritası

**Aşama:** 5/5 (Vizyon → Gereksinimler → Alan modelleme → Sistem tasarımı → **Mevcut kodla karşılaştırma**)
**Durum:** Onaylandı (2026-12-15). **2026-12-26 değişikliği:** Redis kalıyor (ADR-008); A2 iptal edildi.
**Tarih:** 2026-12-15
**Girdi:** [01](01-vision.md)–[04](04-system-design.md), mevcut kod (`dev` dalı, `eea16e0`: 19 birleşmiş PR, ~12.700 satır, 325 test)

**Yöntem ve sınırı:** Kod yapı düzeyinde okundu: klasörler, aggregate'ler, tüketiciler, kısıtlar, yapılandırma. Kararı belirleyen noktalar satır düzeyinde doğrulandı ve aşağıda dosyasıyla birlikte veriliyor. Satır satır tam bir inceleme yapılmadı. Her yol haritası adımı, dokunduğu kodu o adımın başında ayrıntılı olarak inceler; bu adımlarda proje sahibiyle birlikte "uçtan uca anlama" da yapılır.

**Kararlar:** Kalır · Değişir (korunur ama değişir) · Silinir · Yeni (kodda yok).

---

## 1. Özet

- **Kodun çoğu kalıyor.** Outbox/inbox, modül sınırları ve mimari testler, PostGIS bölge değerlendirmesi, telemetri alım hattı, komut geçidi, kilit açma akışı ve zor problem testleri yeni tasarımla uyumlu.
- **Büyük değişiklikler üç yerde:**
  - Tahsis Kiralama'dan Filo'ya taşınıyor (ADR-006).
  - Fleet'in iç MDS durum makinesi türetilmiş duruma dönüyor.
  - Identity Keycloak'a geçiyor (ADR-009).
- **Silinenler:** Kendi JWT/refresh token kodumuz. Redis **silinmiyor** (ADR-008).
- **Dört kritik boşluk kodda doğrulandı:**
  - Outbox 1 sn aralıkla tarıyor.
  - Cihaz, araç kimliğiyle tutuluyor.
  - Komutlar cihaz yeniden bağlanınca tekrar gönderilmiyor.
  - Bağlantı takibi (LWT/status) yok.
- **Kodda hiç olmayan modüller:** Saha operasyonu, Vaka, Veri paylaşımı, Bildirim, Hesap'ın alana özgü kısmı.

## 2. Modül modül karar

### 2.1 Ortak altyapı (BuildingBlocks, Api, testler, deploy)

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Entity, AggregateRoot, Result, Error, strongly-typed ID, Money, GeoPoint | `BuildingBlocks.Domain`, `.Contracts` | Kalır | Tasarımla uyumlu |
| Outbox tablosu, domain event → outbox interceptor'ı, `FOR UPDATE SKIP LOCKED` ile yayın | `Messaging/Outbox/*` | Kalır | ADR-015; çok kopyada güvenli (ADR-013) |
| Outbox aktarıcısının **1 sn'lik taraması** | `OutboxProcessor.cs:42-46`, Api `appsettings.json` `PollingInterval: 00:00:01` | **Değişir** | Kilit açma yolunda 4 outbox atlaması var, yani en kötü durumda ~4 sn gecikme. NFR-PERF-01'in 500 ms'lik sistem bütçesi tutmaz. Commit sonrası sinyal + gecikme metriği gerekiyor (04 §4) |
| Inbox, `IdempotentConsumer` | `Messaging/Inbox/*` | Kalır | ADR-015 |
| Sürümlü durum aktarımı (outbox'sız yayın, inbox'sız tüketici) | — | **Yeni** | ADR-015; konum ve batarya olayları |
| Modül başına `DbContext`, şema, snake_case, tek `NpgsqlDataSource` | `Persistence/*` | Kalır | ADR-003, K32 |
| Modüller arası paylaşılan transaction | — | **Yeni** | ADR-006: Filo'nun tahsis komutları çağıranın bağlantı ve transaction'ına katılır. Tek `NpgsqlDataSource` bunu kolaylaştırır. Mimari testte tek izinli istisna olarak tanımlanır |
| Kendi JWT doğrulaması | `Auth/*` | **Değişir** | ADR-009: Keycloak'ın JWKS'i ile doğrulama, rol → politika |
| Redis kurulumu | `Redis/RedisExtensions.cs`, compose `redis` servisi, `appsettings.Development.json` | Kalır | ADR-008 |
| Gözlemlenebilirlik kurulumu | `Observability/*` | Kalır | ADR-010; MQTT iz yayılımı ileride eklenir |
| Mimari testler | `tests/EScooterSharing.ArchitectureTests` | Değişir | ADR-006 istisnası, mevzuat profili sınırı (ADR-022), yeni modüller |
| Testcontainers altyapısı | `tests/EScooterSharing.TestInfrastructure` | Değişir | Keycloak girer; Redis kalır |
| Docker Compose | `deploy/docker-compose.yml` | Değişir | `keycloak` girer; `redis` kalır |
| Avrupa/İstanbul dönem yardımcısı | — | **Yeni** | NFR-OPS-05 |

### 2.2 Hesap (bugün: Identity)

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Kayıt, giriş, çıkış, refresh, parola özeti, token fabrikası, refresh token rotasyonu | `Features/Register, Login, Logout, Refresh`, `Infrastructure/AccessTokenFactory.cs`, `PasswordService.cs`, `RefreshToken*` | **Silinir** | ADR-009; Keycloak yapar |
| `User` aggregate'i | `Domain/User.cs` | Değişir | Hesaba dönüşür: Keycloak `sub`, telefon, sözleşme onayı ve verisi, yaş, uygunluk (FR-ID-02, 03, 06, 07) |
| `GET /me` | `Features/GetMe` | Değişir | `GET /accounts/me` + `POST /accounts/me` (hesap açma) |
| `UserRegistered` olayı | `Identity.Contracts` | Değişir | *Hesap açıldı* olur. Bugün Billing bu olayla müşteri kaydı açıyor |
| `UserId` | `Identity.Contracts/UserId.cs` | Kalır | Diğer modüller kullanıyor |
| Uygunluk okuması, ödeme yöntemi ve borç olaylarının dinlenmesi | — | **Yeni** | FR-ID-07; 03 §6 |
| Modül adı | `Identity` → `Accounts` | Değişir | 03 §4 |

**Yetkinlik notu:** Silinen refresh token rotasyonu ve yeniden kullanım tespiti iyi yazılmış bir koddu. Git geçmişinde kalır (`1659155`). Yeni güvenlik kanıtı ADR-009'daki listedir.

### 2.3 Filo

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Araç kaydı, araç tipi, seed | `Domain/Vehicle.cs` (`Register`), `VehicleType.cs`, `Seeding/*` | Kalır | FR-FL-01 |
| **İç MDS durum makinesi** | `Domain/VehicleStateMachine.cs`, `VehicleEventType.cs`, `Vehicle.Apply` | **Değişir** | 03 §3.1: durum bileşenlerden türetilir. Hizmet durumu kendi küçük makinesiyle kalır; MDS bir görünüm olur |
| Durum geçmişi | `VehicleStateTransition*` | Değişir | Türetilmiş durum değişimlerini kaydeder (FR-FL-02) |
| Rentals olaylarını dinleyen tüketiciler | `IntegrationEventHandlers/TripStartedConsumer.cs`, `VehicleReservedConsumer.cs`, `RentalUnlockFailedConsumer.cs` | **Silinir** | ADR-006: tahsis ve fazı aynı transaction'da değişir. Olay gerekmez, ARCHITECTURE.md K33'teki yarış penceresi de kapanır |
| `VehicleStateChanged` tüketicisi ve olayı | `VehicleStateChangedConsumer.cs`, `Fleet.Contracts/VehicleStateChanged.cs` | Değişir | *Araç durumu değişti* (türetilmiş + MDS görünümü), 03 §6 |
| Konum tüketicisi | `VehiclePositionChangedConsumer.cs` | Değişir | Sürüm karşılaştırması, inbox yok (ADR-015); kilit durumu, doğruluk, konum yaşı |
| Redis GEO indeksi ve yeniden kurma servisi | `Infrastructure/Geo/*` (`FleetGeoIndex`, `GeoIndexRebuildService`, `VehicleGeoProjection`) | Değişir | Kalır (ADR-008). B4'te "kiralanabilir" formülünü izler |
| Yakındaki araçlar, PostGIS yolu | `Features/GetNearbyVehicles/PostGisNearbyVehicles.cs` | Kalır | Redis erişilemezse yedek yol; aynı "kiralanabilir" formülüyle filtrelenir |
| `IFleetModuleApi.GetVehicleAsync` | `Fleet.Contracts/IFleetModuleApi.cs` | Değişir | Doğruluk, konum yaşı, kilit durumu, bağlantı eklenir (ADR-016) |
| Tahsis, tahsis fazı, "bırak + hizmet durumu" komutu | — | **Yeni** | ADR-006 |
| Cihaz eşleme / değiştirme | — | **Yeni** | FR-FL-01; Telemetry'ye olay |
| Filo bandı | — | Yeni (M2) | FR-FL-06 |
| Konum sütun tipi | `VehicleConfiguration.cs:43` (`GeoPointToPointConverter.ColumnType`) | Kontrol edilecek | ADR-023 `geography(Point)` istiyor; mevcut tip adımın başında doğrulanacak |

### 2.4 Cihaz iletişimi (bugün: Telemetry servisi) ve simülatör

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| MQTT bağlantısı ve yeniden bağlanma | `Mqtt/MqttConnection.cs`, `MqttOptions.cs` | Kalır | — |
| Cihaz kimlik bilgisi + ACL, **Mosquitto dinamik güvenlik eklentisi** | `Mqtt/DynamicSecurityClient.cs`, `Provisioning/*` | Kalır | ADR-018'in açık bıraktığı soru burada cevaplanmış: dinamik güvenlik eklentisi. İptal eklenir |
| Alım hattı, doğrulama, toplu yazma, günlük partition | `Ingestion/*`, `Infrastructure/TelemetryPartitionMaintenance.cs` | Kalır | ADR-003 |
| Telemetri anahtarı `(vehicle_id, epoch, seq, device_ts)` | migration `TelemetryIngestion` satır 77 | **Değişir** | `device_id`'ye geçer (04 §5) |
| `Device` aggregate'inin araç kimliğiyle tutulması | `Devices/Device.cs:31` (`VehicleId => Id`) | **Değişir** | Cihazın kendi kimliği + araca eşleme (FR-FL-01, 03 §1.2) |
| Sıra kontrolü `(epoch, seq)` | `Device.cs:72-78` | Kalır | NFR-CON-02 |
| Redis son durum önbelleği | `Ingestion/VehicleStateCache.cs` | Kalır | ADR-008; anahtar B1'de `device_id` kullanımına göre gözden geçirilir |
| Konum olayının içeriği | `Contracts/Vehicles/VehiclePositionChanged.cs` | Değişir | `IsOnTrip` var ama kilit durumu yok; `Locked` + sürüm `(epoch, seq)` eklenir. Outbox'sız yayına geçer (ADR-015) |
| Komut tablosu, gönderme, 3 yeniden deneme, süre dolumu, geç onay | `Commands/*` | Değişir | Kalır, ama **cihaz yeniden bağlanınca bekleyen komutların yeniden gönderimi yok** ve MQTT mesajının süresi komutun süresine eşit (`CommandGateway.cs:69`). Kilit için uzun teslim süresi + bağlantı gelince yeniden gönderim (ADR-004, ADR-016) |
| Bağlantı takibi (status/LWT + yaşam sinyali) | — | **Yeni** | Servis `status` konusunu dinlemiyor. FR-DV-04 |
| "Konum iste" komutu, hareket hâlinde kilidi reddetme | — | **Yeni** | ADR-016, FR-DV-07 |
| Bölge seti dağıtımı | — | Yeni (M2) | ADR-007 |
| Simülatör: LWT, kalıcı status, telemetri, komutları idempotent işleme | `src/Tools/EScooterSharing.Simulator/*` | Kalır | — |
| Simülatör: hareket hâlinde kilit reddi, konum isteği, çevrimdışı tampon, bölge seti | — | Yeni | ADR-016, ADR-017 |
| Senaryo sürücüsü (aktörler) | — | Yeni | 04 §3 |

### 2.5 Bölgeler (bugün: Zones)

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Kural çözümleme (öncelik, araç tipi, global kural) | `Domain/ZoneRuleResolver.cs` ve domain | Kalır | GBFS kural modeli iç model olarak iyi |
| Değerlendirme, GPS toleransı | `Evaluation/ZoneEvaluator.cs` | Kalır | Tolerans çemberi `geography` ile metre cinsinden üretilip `geometry`'ye çevriliyor; sorgu `z.geom` üzerindeki GiST indeksini kullanabiliyor. ADR-023'ün ifade indeksi yalnızca "en yakın izinli alan (metre)" için gerekecek |
| GBFS içe aktarma | `Import/Gbfs*`, `ZoneImporter.cs` | **Değişir** | İçe aktarma GeoJSON olur (inceleme R1). Ayrıştırıcının GBFS kısmı Veri paylaşımı'nın GBFS yayınına örnek olarak kalabilir |
| Bölge seti sürümü, hizmet alanı türü, geçerlilik aralığı, ilçe kotası, en yakın izinli alan | — | Yeni | FR-ZN-01, 05, 07, 08 (bir kısmı M2) |
| Sunucu tarafı yolculuk denetimi | — | Yeni (M2) | ADR-007 |

### 2.6 Ödeme (bugün: Billing)

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Fiyat planı, `ValidFrom/ValidTo` | `Domain/PricingPlan.cs:68` | Değişir | Sürümleme var; vergi ve yuvarlama kuralı eklenir (FR-PY-01, 10) |
| Ödeme yöntemi ekleme ve listeleme | `Features/AddPaymentMethod`, `ListPaymentMethods` | Değişir | Silme eklenir; olayları Hesap'a gider (FR-PY-08) |
| Provizyon ve bırakma (idempotency anahtarlı) | `Domain/Payment.cs`, `IntegrationEventHandlers/*` | Kalır | FR-PY-02 |
| Müşteri kaydının `UserRegistered` ile açılması | `UserRegisteredConsumer.cs`, `Domain/Customer.cs` | Değişir | *Hesap açıldı* olayına bağlanır (ADR-009) |
| Sahte sağlayıcı | `Payments/FakePaymentProvider.cs` | Değişir | Zaman aşımı ve durum sorgusu taklidi (ADR-024) |
| Sağlayıcı arayüzü | `Payments/IPaymentProvider.cs` | Değişir | Tahsilat, ek provizyon, iade, durum sorgusu (ADR-024) |
| Tahsilat, fatura, borç | — | **Yeni** | FR-PY-03, 06 (eski 4.6) |
| Ek provizyon, iade, e-fatura adaptörü | — | Yeni (M2) | FR-PY-05, 09, 11 |

### 2.7 Kiralama (bugün: Rentals)

| Parça | Dosya | Karar | Neden |
|---|---|---|---|
| Durum makinesi, olay kaydı (`rental_events`), komut kaydı | `Domain/Rental.cs`, `RentalEvent.cs`, `RentalCommand.cs` | Kalır | Genişler: bitirme durumları |
| **Araç başına açık kiralama unique indeksi** | `RentalConfiguration.cs:34` | **Silinir** | ADR-006: araç tekliğini Filo'daki tahsis korur |
| Kullanıcı başına açık kiralama unique indeksi | `RentalConfiguration.cs:35` | Kalır | FR-RT-02'nin sürücü yüzü Kiralama'da kalır |
| `Idempotency-Key` (aynı transaction, yalnızca başarı saklanır) | `Domain/IdempotencyKey.cs`, `StartRentalHandler.cs` | Değişir | Eşzamanlı aynı anahtar davranışı (04 §6.1) |
| Başlatma: Fleet'ten okuma + bölge kontrolü | `StartRentalHandler.cs` | Değişir | Tahsis aynı transaction'da (ADR-006); uygunluk Hesap'tan |
| `VehicleReserved` / `TripStarted` → Fleet | `Rental.cs` domain olayları, mapper'lar | Değişir | Fleet'e olay olarak değil, tahsis fazı olarak (ADR-006). `TripStarted` Ödeme ve Veri paylaşımı için kalır |
| Kilit açma, `UnlockTimeoutSweeper`, geç onay telafisi | `Infrastructure/UnlockTimeoutSweeper.cs`, tüketiciler | Kalır | ADR-016'nın başlangıç yarısı zaten bu |
| Bitirme, eski konum kuralı, kilit bekliyor, bitişten sonra hareket, zorla bitiş, güzergâh özeti | — | **Yeni** | FR-RT-04, 05, 08, 09, 10, 11 |
| Zor problem testleri | `DoubleRentalRaceTests`, `UnlockTimeoutTests`, `PaymentAnswerConsumerTests` | Değişir (zayıflatılmadan) | Çift kiralama testi Filo tahsisine karşı çalışır; aynı 50 paralel istek, aynı tek kazanan |

### 2.8 Kodda olmayan modüller

| Modül | Ne zaman |
|---|---|
| Saha operasyonu (tek görev türüyle başlar) | M1 |
| Vaka, Veri paylaşımı (U-Net sahte adaptörüyle), Bildirim | M2 |

## 3. Kurallar ve dokümanlar

| Kural / bölüm | Nerede | Yeni tasarım | Öneri |
|---|---|---|---|
| "ARCHITECTURE.md tek doğruluk kaynağıdır" | CLAUDE.md giriş, ARCHITECTURE.md başlık | `OESC/Tasarım/` | ARCHITECTURE.md bir "tarihçe" dokümanına dönüşür: başına yönlendirme notu eklenir, içeriği silinmez. K kararları tarih olarak kalır |
| Redis kuralları | CLAUDE.md "Mimari kurallar", "Komutlar" | ADR-008 | Kalır: Redis verisi türetilmiştir |
| "Durum değişikliği yalnızca olayla" | CLAUDE.md "Mimari kurallar" | ADR-006 istisnası | Kurala istisna cümlesi + ADR bağlantısı |
| "Event yayını yalnızca Outbox" | CLAUDE.md "Mimari kurallar" | ADR-015 istisnası | Sürümlü durum aktarımı istisnası |
| Proje özeti modül listesi | CLAUDE.md "Proje özeti" | 03 §4 | Güncellenir |
| Lisans kuralı | CLAUDE.md "Paketler ve lisans" | ADR-021 | İki katman |
| Yol haritası, "M1 hedefi", "M1 bitince dur" | CLAUDE.md "Çalışma şekli" | §4 | Yeni yol haritasına bağlanır; "anlamadan ilerleme" kuralı korunur |
| Yetkinlik tablosu | ARCHITECTURE.md §1 | ADR-009 | `OESC/Tasarım/competency.md`'ye taşınır, "Güvenlik" satırı yeniden yazılır |
| Cihaz kimlik bilgisi yöntemi | 04 ADR-018 | Kodda dinamik güvenlik eklentisi | ADR-018 güncellenir: seçim yapıldı |

## 4. Yeni yol haritası

*(2026-12-26: faz ve kilometre taşı ayrımı (Faz A–F, M1–M3) kaldırıldı. Önce MVP yapılır, kalan işler aynı listeden sürer.)*

Her adım **tek PR**. Her adımın başında, dokunduğu kodun uçtan uca incelemesi proje sahibiyle birlikte yapılır. Adım bitince "ne yapıldı / neden / nereye bakmalı / yetkinlik" özeti yazılır.

### MVP

*(2026-12-26: yedi adımın hepsi tamamlandı.)*

**Hedef:** Sürücü kayıt olur, aracı bulur, kiralar, yolculuğu bitirir ve ücret sahte ödeme sağlayıcısından tahsil edilir. MVP simülatörle çalışan bir gösterimdir, yasal olarak işletilemez.

**Kapsam: 7 adım** (proje sahibi seçti, 2026-12-26). Yapım sırası 8 → 3 → 10 → 11 → 16 → 17 → 20.

| Sıra | İş | MVP'deki hâli |
|---|---|---|
| 8 | Konum olayı | Sıra numarası `(epoch, seq)` eklenir, Filo kilit durumunu ve doğruluğu saklar. Yayın bugünkü gibi outbox'tan |
| 3 | Modüller arası paylaşılan transaction | Tam |
| 10 | Filo: araç tahsisi | Tahsis tablosu, hizmet durumu, kiralanabilirlik kuralı (batarya eşiği dahil) ve tahsis arayüzü. Henüz kimse çağırmaz |
| 11 | Kiralama başlatmayı tahsise taşıma | Tam. Filo'nun kiralama olayı tüketicileri kalkar, araç durumu türetilir (10. adımdan buraya taşındı) ve harita kiralanabilirlik kuralına geçer |
| 16 | Yolculuk bitirme | Mevcut bölgelerle park kontrolü, süre ve tahmini ücret, eski konumda bitişi kabul edip işaretleme, hareket hâlinde kilit reddi. Anlık konum isteme, saha görevi, vaka, güzergâh özeti ve en yakın alan yok |
| 17 | Tahsilat | Vergi, yuvarlama, tek tahsilat (zaman aşımında durum sorgusu), borçlu sürücüyü engelleme. Fatura, ek provizyon, iade, yöntem silme ve borcu ödeme yolu yok |
| 20 | Simülatör ve uçtan uca test | Tek senaryo: bir yolculuk |

Keycloak, sözleşme, yaş ve telefon (4, 5, 6, 19) MVP dışındadır; gerçek kullanıcıdan önce zorunludur.

**MVP'yi etkilemeyen açık konular:** taşıma kütüphanesi (ADR-005), Elasticsearch ve S3, canlı demo haritası, dağıtım hedefi, cihazda mTLS.

### Bütün işler

Parantez içi 2026-12-15 kodlarıdır; "ek" o planda adımı olmayan iştir. Başka dokümanlardaki A–F kodları bu listeden okunur. Sıra bağımlılıklara göredir; MVP, bağımlılıkları kırpılmış hâliyle yukarıdaki adımları önden alır.

| Sıra | İş | Önce gereken |
|---|---|---|
| 1 | Outbox: commit sonrası sinyal (< 100 ms testi), gecikme metriği, taşıma kütüphanesi kararı (A3) | — |
| 2 | İzleme: OTel Collector, Prometheus, Tempo, Grafana (B0) | — |
| 3 | Modüller arası paylaşılan transaction + mimari test istisnası (A4) | — |
| 4 | Keycloak, Hesap modülü, roller, rate limiting (A5 + ek) | — |
| 5 | Mevzuat profili iskeleti, İstanbul dönem yardımcısı (C3'ün yarısı) | 4 |
| 6 | Sözleşme onayı ve verisi, yaş, telefon, hesap silme (C3 + ek) | 5 |
| 7 | Cihaz kimliği ve araç eşlemesi, operatör araç kaydı ve filo görünümü (B1 + ek) | 4 |
| 8 | Sürümlü konum olayı (B2) | 7 |
| 9 | Bağlantı takibi, bekleyen komutların yeniden gönderimi (B3) | 7 |
| 10 | Filo: araç tahsisi ve türetilmiş durum (B4) | 3, 8 |
| 11 | Kiralama başlatmayı tahsise taşıma (B5) | 10 |
| 12 | Saha modülü, görev temeli, elle görev, batarya görevi (B8 + ek) | 10 |
| 13 | Vaka modülü, devrilme uyarısı (C4) | 8 |
| 14 | Bildirim modülü (C5) | 4 |
| 15 | Bölgeler: GeoJSON, sürümlü set, harita uç noktası (C1) | — |
| 16 | Yolculuk bitirme, süre ve tahmini ücret görme (B6 + ek) | 9, 11, 12, 13, 15 |
| 17 | Tahsilat, borç, ödeme yöntemi silme (B7 + ek) | 16 |
| 18 | Ek provizyon, iade, e-fatura sahte adaptörü, zorla bitiş (C8) | 17 |
| 19 | Kiralamaya uygunluk (B9) | 6, 17 |
| 20 | Simülatör senaryo sürücüsü, uçtan uca test (B10) | 12, 19 |
| 21 | Bölge setinin cihaza dağıtımı, sunucu denetimi (C2) | 9, 15 |
| 22 | Kalan saha görevleri, yasal süreler, filo bandı ve kota (C7) | 12, 14, 15 |
| 23 | U-Net sahte adaptörü, aylık rapor (C6) | 6, 13 |
| 24 | Telemetri sağlamlaştırma, GPS filtresi, backfill, saklama ve imha (C9) | 8 |
| 25 | Rezervasyon, GBFS v3 yayını (D1) | 11, 15 |
| 26 | SignalR ile canlı konumlar (T1) | 8, 10 |
| 27 | API gateway (T2) | 4 |
| 28 | İlk k6 ölçümü (T3) | 20 |
| 29 | TimescaleDB (F1) | 24 |
| 30 | Kafka telemetri akışı (F2) | 24 |
| 31 | Cihaz protokolü dokümanı, MQTT 3.1.1 adaptör örneği (D2) | 21, 24 |
| 32 | Üretim imajları, Helm, Terraform, CD, çok kopya, yedekten dönüş (E; birkaç PR) | 27, 30 |
| 33 | Kaos senaryoları (D3) | 30 |
| 34 | Yük testi ve performans raporu, PostGIS–Redis GEO karşılaştırması (D4) | 32 |
| 35 | Kapsam raporu, README, diyagramlar (D5) | hepsi |

### Eski adımların karşılığı

Bu tablo ARCHITECTURE.md'deki eski numaraları 2026-12-15 kodlarına (A, B, C, D, E) bağlar. Bu kodların bugünkü sırası yukarıdaki listede parantez içindedir.

| Eski | Yeni |
|---|---|
| 4.4 sürüşü bitirme | B6 |
| 4.6 tahsilat | B7 |
| 2.4 tekrar/sıra, 2.5 GPS, 2.6 bağlantı, 2.8 backfill | B2, B3, C9 |
| 3.3 yolculukta bölge | C2 |
| 4.5 rezervasyon | D1 |
| Faz 5 (bildirim, iz, yetki) | C5, A5, ADR-010 adımları |
| Faz 6 (GBFS, kaos, README, k6, kapsam) | Faz D |
| Faz 7 | Faz E |

## 5. Açık riskler

[04 §11](04-system-design.md#11-açık-riskler) aynen geçerli. Bu aşamada eklenen tek risk:

| # | Risk | Ne zaman |
|---|---|---|
| R-09 | A4'teki paylaşılan transaction'ın EF Core ile iki `DbContext` arasında (aynı bağlantı + `UseTransaction`) temiz kurulup kurulamayacağı | A4'ün başında küçük bir deneme (spike). **Kapandı (2026-12-26, adım 3):** kuruluyor. Katılan context `SetDbConnection` + `UseTransactionAsync` ile çağıranın bağlantısına geçer (`SharedTransactionExtensions`); commit, iki yönde geri alma, outbox satırları ve DI'dan gelen kullanılmış context `SharedTransactionTests` ile doğrulandı |
