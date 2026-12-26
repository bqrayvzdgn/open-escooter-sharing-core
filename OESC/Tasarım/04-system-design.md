# 04 — Sistem tasarımı

**Aşama:** 4/5 (Vizyon → Gereksinimler → Alan modelleme → **Sistem tasarımı** → Mevcut kodla karşılaştırma)
**Durum:** Onaylandı (2026-12-15); inceleme bulguları işlendi ([review-01-04.md](review-01-04.md))
**Girdi:** [01-vision.md](01-vision.md), [02-requirements.md](02-requirements.md), [03-domain.md](03-domain.md)

Bu aşama 03'teki alan modelini çalışan bir sisteme çevirir: hangi parçalar ayrı çalışır, nasıl konuşurlar, veri nerede durur, hangi teknoloji neden seçildi. Her önemli seçim bir **ADR** (Architecture Decision Record) olarak yazıldı (§7). Her ADR dört parçadan oluşur: bağlam, karar, elenen alternatifler, bedel.

**Seçim ilkesi (01 §6):** Teknoloji gereksinimden çıkar. Bir teknoloji yalnızca proje sahibinin öğrenme hedefi için seçildiyse bu açıkça yazılır.

---

## 1. Mimariyi belirleyen etkenler

| Etken | Kaynak | Tasarıma etkisi |
|---|---|---|
| Ölçek küçük: yoğun saatte ~81 cihaz mesajı/sn, ~360 eşzamanlı yolculuk; tasarım payı 10× | 02 §4 | Dağıtık veritabanı, mikroservis, Kafka gerekmiyor (öğrenme için sonradan eklenecekler: ADR-025) |
| Ekip küçük: 2 backend geliştirici | 01 §2 | Az sayıda dağıtım birimi; işletme yükü düşük |
| Çift tahsis, çift tahsilat, kayıp iş olayı = 0 | NFR-CON-01 | Değişmezler veritabanı kısıtıyla ve tek transaction'la; iş olayları outbox ile; tüketiciler idempotent |
| Kesintide iş verisi kaybı yok | NFR-AVL-02, FR-RP-02 | Kalıcı kuyruklar, yeniden deneme; komutların doğruluk kaynağı geçidin tablosu |
| Yasak bölgede anında yavaşlama, bağlantı yokken bile | FR-ZN-03, yönetmelik 16(10) | Bölge kuralının cihazda uygulanması (ADR-007) |
| Cihaz mesajları tekrar eder, sırası bozulur | NFR-CON-02 | `(epoch, seq)` ile sıralama; tekilleştirme |
| Veri Türkiye'de, yabancı buluta bağımlılık yok | NFR-OPS-04 | Kendi sunucunda barındırılabilen açık kaynak bileşenler |
| Sağlayıcı ve ülke bağımsızlığı | NFR-OPS-03, NFR-MNT-02 | Her dış sistemin önünde ACL + sahte uygulama; mevzuat profili (ADR-022) |

## 2. C4 — Seviye 1: Sistem bağlamı

```mermaid
flowchart TB
    R([Sürücü<br/>mobil uygulama])
    F([Saha görevlisi<br/>saha uygulaması])
    O([Operasyon ve destek<br/>panel])
    DEV([Scooter cihazı])

    CORE[["<b>Open E-Scooter Sharing Core</b><br/>kiralama, filo, bölge, ödeme,<br/>saha operasyonu, veri paylaşımı"]]

    PAY[(Ödeme sağlayıcısı)]
    INV[(e-Fatura sağlayıcısı)]
    UNET[(U-Net)]
    BEL[(Belediye bölge verisi)]
    AGE[(Yaş doğrulama)]
    MSG[(E-posta / SMS / push)]
    PUB([Üçüncü taraf uygulamalar])

    R -->|HTTPS / JSON| CORE
    F -->|HTTPS / JSON| CORE
    O -->|HTTPS / JSON| CORE
    DEV <-->|MQTT 5 / TLS| CORE
    CORE -->|provizyon, tahsilat, iade| PAY
    CORE -->|fatura| INV
    CORE -->|konum, sözleşme verisi, rapor| UNET
    BEL -->|GeoJSON| CORE
    CORE -->|doğrulama isteği| AGE
    CORE -->|bildirim| MSG
    PUB -->|GBFS v3| CORE
```

Uygulamalar (sürücü, saha, panel) core'un **dışında**. Core'un sınırı HTTP API ve cihaz protokolü (ADR-017).

## 3. C4 — Seviye 2: Konteynerler

```mermaid
flowchart TB
    subgraph Clients["İstemciler"]
        APPS([Uygulamalar])
        DEV([Scooter cihazları])
    end

    subgraph Core["Open E-Scooter Sharing Core"]
        IDP["<b>Kimlik sağlayıcı</b><br/>Keycloak<br/>giriş, token, roller"]
        API["<b>Core API</b><br/>.NET modüler monolit<br/>Hesap · Filo · Bölgeler · Kiralama · Ödeme<br/>Saha · Vaka · Veri paylaşımı · Bildirim"]
        GW["<b>Cihaz geçidi</b><br/>.NET servis<br/>Cihaz iletişimi context'i"]
        MQ["<b>MQTT aracısı</b><br/>Mosquitto"]
        BUS["<b>Mesaj aracısı</b><br/>RabbitMQ"]
        CACHE[("<b>Redis</b><br/>GEO indeksi, son durum<br/>(türetilmiş)")]
        DB[("<b>Core veritabanı</b><br/>PostgreSQL + PostGIS<br/>context başına şema")]
        TDB[("<b>Telemetri veritabanı</b><br/>PostgreSQL<br/>günlük partition")]
    end

    EXT[(Dış sağlayıcılar<br/>ödeme, e-fatura, U-Net, bildirim, yaş)]

    APPS -->|HTTPS + JWT| API
    APPS -->|OIDC + PKCE giriş| IDP
    API -->|token doğrulama, JWKS| IDP
    DEV <-->|MQTT 5, cihaz başına kimlik| MQ
    GW <-->|MQTT 5, kalıcı oturum| MQ
    API <-->|iş olayları (outbox), konum olayları| BUS
    GW <-->|iş olayları (outbox), konum olayları| BUS
    API --> DB
    API --> CACHE
    GW --> CACHE
    GW --> TDB
    API -->|ACL'ler| EXT
```

| Konteyner | Sorumluluğu | Neden ayrı |
|---|---|---|
| **Core API** | 03'teki 9 iş context'i, her biri bir modül | Tek dağıtım birimi; modül sınırları derleme ve testle korunur (ADR-001) |
| **Cihaz geçidi** | Cihaz iletişimi: kimlik bilgisi, telemetri, tekrar/sıra, bağlantı takibi, komut teslimi, bölge seti dağıtımı, üretici adaptörleri | Yük profili ve dağıtım döngüsü farklı; Core API yeniden başlarken cihaz mesajları alınmaya devam eder (ADR-001) |
| **MQTT aracısı** | Cihaz bağlantıları, kalıcı oturum, LWT, kanal ACL'si | Cihaz protokolü (ADR-004, ADR-017) |
| **Mesaj aracısı** | Context'ler ve iki servis arası olaylar | Teslim garantisi, yeniden deneme (ADR-005) |
| **Core veritabanı** | Context başına bir şema; şemalar arası FK yok | Tek küme, işletmesi basit; tahsis transaction'ı mümkün (ADR-003, ADR-006) |
| **Telemetri veritabanı** | Ham telemetri geçmişi, cihaz son durumu, komutlar | Yazma yükü ve saklama politikası farklı (ADR-003) |
| **Kimlik sağlayıcı** | Giriş, token, roller, personel hesapları | Kimlik doğrulama "Genel" context; hazır çözüm (ADR-009) |
| **Redis** | Yakındaki araçlar indeksi, cihaz son durum önbelleği | Türetilmiş veri; kaybolursa PostgreSQL'den yeniden kurulur (ADR-008) |

**Simülatör (geliştirme ve demo):** İki parçadan oluşur (01 §5 ölçüt 2):
- **Cihaz simülatörü:** cihaz protokolünün zorunlu ve opsiyonel özelliklerini (bölge seti dahil) taklit eder. Tekrar, sıra bozma, GPS gürültüsü ve bağlantı kopması enjekte edebilir.
- **Senaryo sürücüsü:** sürücü, saha, operasyon ve destek aktörlerini API üzerinden oynatır ("Kıyı Mobilite'nin bir günü"). Yük testinin de temelidir.

Ayrıca Mailpit (sahte e-posta) ile sahte ödeme, e-fatura, yaş doğrulama ve U-Net sağlayıcıları.

## 4. Konuşma biçimleri

| Etkileşim | Biçim | Neden |
|---|---|---|
| Uygulama → core | REST/JSON, OpenAPI, RFC 9457 hata gövdesi | Standart, araç desteği bol |
| Uzun süren işlem (kilit açma 1–3 sn) | `202 Accepted` + durum sorgulama | ADR-014 |
| Durum değiştiren `POST` | `Idempotency-Key` başlığı | Ağ tekrarı ikinci kiralama yaratmaz (FR-RT-03) |
| Modül → modül, **okuma** | Süreç içi arayüz çağrısı | Ucuz, tutarlı; aynı süreç |
| Modül → modül, **durum değişikliği** | İş olayı, outbox üzerinden | Gevşek bağ, kayıpsız teslim (ADR-015) |
| **İstisna 1: araç tahsisi** | Filo'nun tahsis komutu, çağıranın transaction'ına katılır | Değişmez Filo'da; sürücüye anında `409` (ADR-006) |
| **İstisna 2: konum olayları** | Outbox'sız yayın; tüketici sürüm karşılaştırır | Sürümlü durum aktarımı; kaybı bir sonraki telafi eder (ADR-015) |
| Core API ↔ Cihaz geçidi | Olaylar (RabbitMQ) | Ayrı süreçler; teslim garantisi |
| Cihaz geçidi ↔ cihaz | Core cihaz protokolü: MQTT 5, QoS 1, kalıcı oturum | ADR-017 |

**İş olaylarının teslim garantisi (ADR-015):**
- Her iş olayı, iş verisiyle **aynı transaction'da** outbox tablosuna yazılır.
- Aktarıcı, commit'ten hemen sonra süreç içi bir sinyalle uyanır. Sinyal kaçarsa kısa aralıklı tarama devreye girer. Aktarım gecikmesi bir tasarım parametresidir (hedef p95 < 50 ms) ve yük testinde ölçülür (NFR-PERF-01).
- Her tüketici, işlediği olayı inbox tablosunda tutar. Aynı olay ikinci kez gelirse atlanır.
- Sonuç: olay en az bir kez teslim edilir, etkisi bir kez uygulanır.

**Zamanlanmış işler:** Core API birden fazla kopyayla çalışabilir. Zamanlanmış işler bu yüzden satır seçerken `FOR UPDATE SKIP LOCKED` kullanır ya da PostgreSQL advisory lock ile tek kopyada çalışır (ADR-013). Bu işler: kiralama bekleme süreleri, görev son tarihleri, U-Net göndericisi, saklama ve imha.

## 5. Veri

| Context | Nerede | Önemli kısıtlar ve yapılar |
|---|---|---|
| Kimlik doğrulama | Keycloak'ın kendi veritabanı | Personel ve sürücü giriş bilgileri; core yalnızca kullanıcı kimliğini (`sub`) bilir |
| Hesap | `accounts` şeması | Sözleşme onayı (sürüm, zaman) ve verisi; T.C. kimlik no uygulama katmanında şifreli; telefon; uygunluk; hassas alan erişimlerinin denetim kaydı |
| Filo | `fleet` şeması | **Tahsis tablosu: araç başına en fazla bir aktif tahsis (kısmi unique indeks)**; tahsis fazı; türetilmiş durum ve **durum geçmişi**; konum `geography(Point)` + GiST |
| Bölgeler | `geofencing` şeması | Bölge seti sürümlü, yayınlanan set salt okunur; bölgenin geçerlilik zaman aralığı (geçici kapatma); ilçe sınırları ve kotaları; coğrafi tip kuralı ADR-023 |
| Kiralama | `rentals` şeması | Kullanıcı başına tek açık kiralama (kısmi unique indeks); idempotency anahtarı aynı transaction'da; bitiş anı ve kaynağı; konum doğrulama işareti; güzergâh özeti ve mesafe |
| Ödeme | `billing` şeması | Fiyat planı sürümleri (`effective_from`); ödeme yöntemi token'ı (kart verisi yok); tahsilat başına idempotency anahtarı (unique); tutarlar `long` minor birim |
| Saha | `field_ops` şeması | Araç başına türünde tek açık görev (kısmi unique indeks); `due_by` indeksli |
| Vaka | `incidents` şeması | Kaza anı telemetri penceresinin kopyası |
| Veri paylaşımı | `data_sharing` şeması | U-Net gönderim kuyruğu (durum, deneme sayısı, gecikme); 1. yıl sonunda günde ~66 bin satır |
| Bildirim | `notifications` şeması | Gönderim kaydı |
| Cihaz iletişimi | Telemetri veritabanı | `telemetry_points`: `PARTITION BY RANGE (device_ts)`, günlük partition + DEFAULT partition; birincil anahtar `(device_id, epoch, seq, device_ts)`; cihaz son durumu; komut tablosu (komutların doğruluk kaynağı) |

**Telemetri birincil anahtarı (inceleme K2):** PostgreSQL, partition'lı bir tablonun birincil anahtarının partition anahtarını içermesini şart koşar. Bu yüzden anahtara `device_ts` girer. Tekrar eden mesaj aynı `device_ts`'i taşıdığı için aynı partition'a düşer ve anahtar onu yakalar. Anahtarda `vehicle_id` değil `device_id` kullanılır: cihaz değiştiğinde eski ve yeni cihazın sıra numaraları karışmaz. Saati bozuk cihazın satırları DEFAULT partition'a düşer. Bu partition partition silmeyle değil, alım zamanına göre periyodik silmeyle temizlenir (ADR-012).

**Core veritabanının yazma yükü (inceleme M3):** Konum olayları outbox ve inbox yazmaz (ADR-015). Tasarım payında Core DB'ye yazanlar şunlar: Filo'nun son konumu (~800 güncelleme/sn, tek satır güncellemesi), U-Net kuyruğu (≈660 bin satır/gün) ve iş olayları. Bu yük tek PostgreSQL için uygundur. Yük testinde ölçülür.

**Zaman (NFR-OPS-05):** Bütün zamanlar `timestamptz` (UTC) saklanır. Aylık rapor, mevsimsel filo bandı ve fatura dönemi gibi takvim sınırları Europe/Istanbul'a göre hesaplanır. Dönem hesabı tek bir yardımcıda yapılır.

**Redis (ADR-008):** Yalnızca türetilmiş veri tutar: Filo'nun yakındaki araçlar GEO indeksi ve cihaz geçidinin son durum önbelleği. Doğruluk kaynağı PostgreSQL'dir.

## 6. Kritik akışlar

### 6.1 Kiralama başlatma (FR-RT-01…03, ADR-006)

```mermaid
sequenceDiagram
    autonumber
    actor U as Sürücü
    participant R as Kiralama
    participant A as Hesap
    participant G as Bölgeler
    participant F as Filo
    participant B as Ödeme
    participant D as Cihaz geçidi
    participant S as Scooter

    U->>R: POST /rentals (Idempotency-Key)
    R->>A: Kiralamaya uygun mu? (okuma)
    R->>G: Başlangıç izinli mi? (okuma)
    Note over R,F: Tek transaction
    R->>F: Tahsis et (çağıranın transaction'ında)
    R->>R: Kiralama + idempotency anahtarı + outbox
    Note over R,F: Commit — ya hepsi ya hiçbiri
    R-->>U: 202 {rentalId} ya da 409 araç dolu
    R--)B: Kiralama istendi
    B--)R: Provizyon alındı
    R--)D: Komut istendi: kilit aç
    D->>S: MQTT QoS 1
    S->>D: onay
    D--)R: Komut onaylandı
    R->>F: Tahsis fazı → on_trip (aynı transaction'da)
    U->>R: GET /rentals/{id} → active
```

- **Çökme:** Tahsis, kiralama ve outbox aynı transaction'da yazılır. Yarıda kalan bir istek hiçbir şey bırakmaz; lease ya da temizleyici gerekmez (inceleme K1, T2).
- **Aynı anahtarla tekrar:** İlk istek commit ettiyse kayıtlı cevap aynen döner. İlk istek hâlâ sürüyorsa anahtarın unique indeksi ikinciyi bekletir; ilk commit edince kayıtlı cevap döner. Bekleme kilit zaman aşımını aşarsa `409 request_in_progress` + `Retry-After` döner.

### 6.2 Yolculuk bitirme (FR-RT-04, 05, 09, 10, FR-ZN-05, 06, FR-DV-07; ADR-016)

1. `POST /rentals/{id}/end`. Kiralama, aracın son konumunu, doğruluğunu ve yaşını Filo'dan okur.
2. **Konum eskiyse** (eşik varsayılan 15 sn): cihaza "konum iste" komutu gider ve kısa süre (varsayılan 5 sn) beklenir.
3. **Taze konum varsa:** Bölgeler'e GPS toleranslı bitiş izni sorulur. İzin yoksa `422` döner: neden + en yakın izinli alan ve uzaklığı. Yolculuk sürer.
4. **Taze konum yoksa:** Bitiş kabul edilir. Yolculuk "konum doğrulanamadı" diye işaretlenir ve Saha'da kontrol görevi açılır. Sürücünün gönderdiği telefon konumu yalnızca kanıt olarak saklanır.
5. **Bitiş anı sabitlenir** (bitir'e basılan an). Ücret buna göre hesaplanır.
6. Kilit komutu gider. Komutun teslim süresi uzundur (varsayılan 24 saat); komutun doğruluk kaynağı geçidin tablosudur (T1).
7. Kiralamanın kendi bekleme süresi kısadır (varsayılan 60 sn):
   - Onay gelirse yolculuk *bitti* olur.
   - Gelmezse *çevrimdışı bitti* olur.
   - İki durumda da tahsis aynı transaction'da bırakılır ve ücret hesaplanır.
8. Araç telemetride "kilitli" bildirene kadar Filo'da **kilit bekliyor** olarak görünür ve kiralanamaz (03 §3.1).
9. Cihaz kilidi "hareket ediyor" diye reddederse geçit komutu teslim süresi dolana kadar kısa aralıklarla (varsayılan 5 sn) yeniden gönderir; araç durunca kilitlenir.
10. Geri gelen konumlar bitiş anından sonra hareket gösterirse *Bitişten sonra hareket algılandı* olayı çıkar: operasyon uyarılır, vaka açılır.

**Zorla bitiş (FR-RT-08):** Destek bitiş anını adaylar arasından seçer: bitir'e basılan an (varsa), son hareket, kilitlenme ya da şimdi. Seçim ve nedeni kayda geçer. Sonrası adım 6'dan devam eder.

### 6.3 Yolculuk sırasında bölge (FR-ZN-03, FR-ZN-07, ADR-007)

1. **Dağıtım:** Bölgeler yeni bir set yayınlayınca cihaz geçidi seti, cihaz için sadeleştirilmiş bir biçimde (yalnızca hizmet alanı, yasak ve hız sınırlı bölgeler) **tek bir kalıcı (retained) MQTT konusuna** yazar. Cihazlar bu konuya abonedir; yeni bağlanan cihaz seti hemen alır. Set boyutunun bir üst sınırı vardır (ayar, varsayılan 256 KB). Sınırı aşan set yayın sırasında reddedilir.
2. **Cihazda:** Cihaz, yaklaşma uyarısını ve kademeli yavaşlamayı kendi konumuna göre anında uygular. Bağlantı kopsa da devam eder. Geçici kapatmalar, bölgelerin geçerlilik zaman aralığı olarak sette yer alır; cihaz bunları kendi saatine göre değerlendirir.
3. **Sürüm kontrolü:** Cihaz her telemetride yüklü set sürümünü bildirir. Geçit bunu güncel sürümle karşılaştırır. Eski sürümde kalan cihaz için metrik üretir ve seti yeniden gönderir.
4. **Sunucu denetimi:** Bölgeler, gelen konumlarla aynı kuralı bağımsız olarak değerlendirir. İhlal görürse ya da cihaz bölge setini desteklemiyorsa **süreli** bir `set_speed_limit` komutu gönderir (ör. 60 sn geçerli). İhlal sürdükçe yeniler, süre dolunca sınır kendiliğinden kalkar. Kimsenin sınırı "kaldırması" gerekmez.
5. **Öncelik:** Cihazda geçerli hız sınırı, bölge setinden gelen sınır ile sunucu komutunun **küçük olanıdır**.
6. İhlaller kaydedilir ve raporlanabilir (FR-RP-06).

### 6.4 Saha görevi (FR-OP-01…07)

1. Politika bir olayı dinler (ör. *Batarya değişti*). Koşul tutarsa görev açılır. Araç başına türünde tek açık görev olabilir; bunu unique indeks korur.
2. Saha görevlisi görevi **üstlenince** görev kaydı ile Filo tahsisi **aynı transaction'da** yazılır (ADR-006).
3. Görevli, kilidi yalnızca tahsis kendisindeyken açabilir. Saha kilit komutu tahsis kontrolünden geçer.
4. Görev tamamlanınca tek bir Filo komutu çalışır: "tahsisi bırak ve hizmet durumunu X yap". Bu komut görev kaydıyla aynı transaction'dadır, böylece arızalı araç arada kiralanabilir görünmez (inceleme K3).
5. Tetikleyen koşul kalkarsa görev "geçersiz" olur. Tahsis almışsa aynı yoldan bırakır.
6. Zamanlayıcı son tarihi yaklaşan ve geçen görevleri bulur, uyarı olayını görev başına bir kez yayınlar.

### 6.5 U-Net gönderimi (FR-RP-01…06, ADR-019)

1. Veri paylaşımı modülü konum ve yolculuk olaylarını dinler, sıklık kuralını uygular ve gönderilecek kaydı **kendi kuyruk tablosuna** yazar. Park hâlindeki değişim için mesafe eşiği ayarlanabilir (varsayılan 25 m). Bu eşik, GPS sapmasının her raporu "değişim" yapmasını önler.
2. Yolculuk başlayınca sözleşme verisi Hesap'tan bir **okuma arayüzüyle** alınır. Şifre çözme Hesap'ın içinde yapılır ve her erişim denetim kaydına yazılır.
3. Gönderici kuyruğu sırayla işler. Hata alırsa artan aralıklarla yeniden dener.
4. "En eski gönderilmemiş kaydın yaşı" metrik olarak yayınlanır. Alarm, yasal pencere (10 dk) dolmadan önce bir eşikte (varsayılan 7 dk) çalar.
5. U-Net biçimi belli olunca yalnızca adaptör yazılır. Biçim belli olana kadar sahte adaptör kullanılır; alan adları MDS Provider'dan alınır.

### 6.6 Ödeme (FR-PY-*, ADR-024)

1. Ödeme yöntemi eklenirken kart bilgisi doğrudan sağlayıcıya gider. Core yalnızca token'ı saklar.
2. Provizyon tutarı fiyat planından hesaplanır. Yolculuk sırasında çalışan ücret provizyonun belirli bir oranına (varsayılan %80) gelince ek provizyon istenir.
3. Bitişte ücret, kiralamanın istendiği andaki fiyat planı sürümüyle ve yuvarlama kuralıyla hesaplanır. Tahsilat provizyonlar üzerinden yapılır. Karşılanamayan fark borç olur.
4. **Belirsiz sonuç:** Sağlayıcı zaman aşımına düşerse adaptör, aynı işlemi yeniden denemeden önce sağlayıcıya işlemin durumunu sorar. Her ödeme adaptörü ya idempotency anahtarını ya da durum sorgusunu desteklemek zorundadır.
5. Fatura, takılabilir e-fatura/e-Arşiv adaptörü ile kesilir.

## 7. Kararlar (ADR)

### ADR-001 — Modüler monolit + ayrı cihaz geçidi
- **Bağlam:** 11 context (biri hazır çözüm), 2 backend geliştirici, küçük ölçek (02 §4). Cihaz iletişimi diğerlerinden farklı: sürekli mesaj alır, iş kuralı az, kesintiye hassas.
- **Karar:** 9 iş context'i tek bir süreçte, modül olarak çalışır. Cihaz iletişimi ayrı bir servistir. Kimlik doğrulama Keycloak'tır (ADR-009). Modül sınırları mimari testlerle korunur.
- **Elenen:**
  - *Context başına mikroservis:* 2 kişiyle 10 servisi dağıtmak, izlemek ve sürümlemek işletme yükünü katlar; ölçek bunu istemiyor.
  - *Tek monolit (cihaz geçidi dahil):* Her iş kodu dağıtımında MQTT bağlantısı düşer, telemetri yükü API'yi etkiler.
- **Bedel:** Modüller aynı süreçte, yani bir modülün bellek sızıntısı hepsini etkiler. Filo ile Kiralama/Saha aynı veritabanına bağlıdır (ADR-006).

### ADR-002 — .NET
- **Bağlam:** Gereksinimlerin hiçbiri belirli bir dili zorunlu kılmıyor.
- **Karar:** .NET (C#).
- **Gerekçe:** Proje sahibinin uzmanlığı ve yetkinlik hedefi. Ayrıca olgun EF Core + Npgsql + PostGIS desteği, MQTT ve OpenTelemetry kütüphaneleri.
- **Elenen:** Go (cihaz geçidi için uygun, ama iki dil küçük ekipte bakım yükü getirir), Java/Kotlin (benzer, ekipte uzmanlık yok).
- **Bedel:** Açıkça bir "ekibin dili" kararı.

### ADR-003 — PostgreSQL + PostGIS; iki veritabanı
- **Bağlam:**
  - Coğrafi sorgular gerekiyor (bölge, yakındaki araç).
  - Güçlü kısıtlar ve modüller arası tek transaction gerekiyor (NFR-CON-01, ADR-006).
  - Veri Türkiye'de, kendi sunucumuzda durmalı (NFR-OPS-04).
  - Tasarım payında saniyede ~1.000 telemetri yazması var.
- **Karar:**
  - PostgreSQL + PostGIS.
  - Core için tek veritabanı, context başına şema.
  - Telemetri için ayrı veritabanı: `device_ts`'e göre günlük partition, birincil anahtar `(device_id, epoch, seq, device_ts)`, bir DEFAULT partition (§5).
  - U-Net kuyruğu Core veritabanında (ADR-019).
- **Elenen:**
  - *Context başına ayrı veritabanı sunucusu:* Ölçek bunu istemiyor. Şema ayrımı ve şemalar arası FK yasağı aynı sınırı sağlıyor. Ayrıca ADR-006'nın tek transaction'ını imkânsız kılar.
  - *Zaman serisi veritabanı (InfluxDB, TimescaleDB eklentisi):* Bu yük yerleşik partition ile karşılanıyor; yeni bir bileşen gerekmiyor (TimescaleDB öğrenme için en sona eklendi: ADR-025).
  - *Alım zamanına göre partition:* Gece yarısını geçen bir tekrar başka partition'a düşer ve yakalanmaz.
- **Bedel:**
  - Telemetri veritabanı günde ~2,6 milyon satır büyür; partition silmeyle yönetilir.
  - DEFAULT partition'ın ayrı bir temizlik kuralı var.
  - Core DB yazma yükü §5'te hesaplandı ve yük testinde ölçülecek.

### ADR-004 — MQTT 5 + Mosquitto
- **Bağlam:**
  - Cihazlar mobil ağda.
  - Çevrimdışı cihaza komutun ulaşması gerekiyor (FR-RT-05).
  - Bağlantı kopması algılanmalı (FR-DV-04).
  - Yetki cihaz başına olmalı (FR-DV-06).
- **Karar:**
  - MQTT 5, QoS 1, kalıcı oturum, LWT. Aracı olarak Mosquitto.
  - **Komutların doğruluk kaynağı aracının kuyruğu değil, geçidin komut tablosudur.** Cihaz bağlanınca geçit bekleyen komutları yeniden gönderir; cihaz komut kimliğiyle tekilleştirir.
  - Aracının kalıcı kuyruğu yalnızca hızlandırıcıdır.
- **Elenen:**
  - *HTTP polling:* Komut gecikir, pil tüketimi yüksek.
  - *WebSocket + kendi protokolümüz:* Kalıcı oturum, LWT ve QoS'u yeniden icat etmek gerekir.
  - *Kümelenebilen bir aracı:* Tasarım payı tek Mosquitto ile karşılanır. Protokol aynı kaldığı için aracı sonradan değiştirilebilir.
  - *Komutu yalnızca aracının kuyruğuna bırakmak:* Mosquitto'nun klasik kalıcılığı belleği periyodik olarak diske yazar, yani çökmede son kayıttan sonraki komutlar kaybolur. Cihazın oturum süresi dolunca kuyruğu da silinir (inceleme T1). Mosquitto 2.1'in SQLite kalıcılık eklentisi değişiklikleri hemen yazar; isteğe bağlı bir iyileştirmedir.
- **Bedel:** Mosquitto tek düğüm; aracı yeniden başlarken cihazlar kısa süre kopar. LWT, kalıcı oturum ve geçidin yeniden gönderimi bunu tolere eder.

### ADR-005 — RabbitMQ; taşıma kütüphanesi 5. aşamada
- **Bağlam:** İki süreç arası ve modüller arası olaylar; kayıp ve çift işleme yok (NFR-CON-01).
- **Karar:**
  - Aracı RabbitMQ. Outbox ve inbox bizim tablolarımızda (ADR-015).
  - Taşıma katmanı (topoloji, tüketici, yeniden deneme) için kütüphane **5. aşamada** seçilir. Seçenekler:
    1. MassTransit 8.x: v9 ticari lisanslı. v8 için resmî duyuruya göre yamalar "en az 2026 sonuna kadar" planlı, yani bakım süresi bitiyor.
    2. MassTransit 8'in topluluk fork'u (OpenTransit).
    3. `RabbitMQ.Client` üzerinde ince bir kendi katmanımız.
  - Outbox/inbox bizde olduğu için kütüphane değişimi taşıma katmanıyla sınırlıdır.
  - **Durum (A1):** Karar hâlâ açık (R-08). A3'ün başında verilir, çünkü A3 taşıma katmanına dokunuyor. O zamana kadar kod ve CLAUDE.md MassTransit 8.x'te kalır.
- **Elenen:**
  - *Kafka:* Olay geçmişini yeniden oynatma ihtiyacı yok, ölçek küçük; işletmesi ağır (öğrenme için yalnızca telemetri akışına, en sonda eklenecek: ADR-025).
  - *Yalnızca süreç içi olaylar:* Cihaz geçidi ayrı bir süreç; ayrıca kalıcılık gerekiyor.
  - *İş olayları için MQTT:* Cihaz protokolü ile iş olaylarını karıştırır.
- **Bedel:** İşletilecek bir bileşen daha. Kütüphane kararı ertelendi.

### ADR-006 — Araç tahsisi Filo'da, çağıranın transaction'ında
- **Bağlam:**
  - 03 §3.1'e göre "araç aynı anda tek sahibe ait" değişmezi Filo'da.
  - Kiralama ve Saha aracı Filo'dan almalı.
  - Görev bitince tahsisin bırakılması ve yeni hizmet durumu tek adımda olmalı.
  - Genel kural ise "modüller arası durum değişikliği yalnızca olayla".
- **Karar:**
  - Filo'nun tahsis komutları (tahsis et, fazı değiştir, bırak, bırak + hizmet durumunu değiştir) **çağıranın veritabanı transaction'ına katılır**. Değişmezi Filo şemasındaki kısmi unique indeks korur.
  - Tahsis, sahibin kaydı (kiralama ya da görev) ve outbox ya birlikte yazılır ya hiç yazılmaz.
  - Bu, olay kuralının **istisnasıdır**; başka bir istisna yalnızca yeni bir ADR ile eklenir.
- **Elenen:**
  1. *Lease ile ayrı transaction:* Kiralama yazılıp tahsis onaylanmadan çökme olursa lease düşer ve araç iki kez kiralanabilir. Onayı güvenilir yapmak, lease temizleyicisi ve PostgreSQL'in indeks koşulunda `now()` kullanılamaması ek karmaşıklık getirir (inceleme K1, T2).
  2. *Olayla tahsis (komut + cevap mesajı):* Kurala uyar, ama sürücü "araç dolu" cevabını sorgulayarak öğrenir ve her ret için telafi gerekir.
- **Bedel:**
  - Filo, Kiralama ve Saha **aynı veritabanında kalmak zorundadır**. Filo ayrı bir servise taşınırsa bu ADR, 1. alternatife ve onun telafilerine dönerek yeniden yazılmalıdır.
  - Modüller arasında paylaşılan bir transaction, mimari testlerde açıkça izin verilen tek bağımlılıktır.
  - Katılan modül **çağıranın bağlantısını** kullanır. PostGIS tipleri sürecin tek veri kaynağında (K32) kayıtlı olduğu için her modülün bağlantısında vardır; dışarıdan elle açılmış bir bağlantıda olmaz.
  - Kilit sırası sabittir: önce sahibin kaydı (kiralama satırı), sonra araç satırı. Onay tüketicisi ile zaman aşımı temizleyicisi bu sayede birbirini kilitlemez.

### ADR-007 — Bölge kuralı cihazda uygulanır, sunucu denetler
- **Bağlam:**
  - Yönetmelik 16(10): yaklaşınca uyarı, girince kademeli olarak 6 km/sa'e düşüş.
  - Kural yalnızca sunucuda değerlendirilirse gecikme telemetri aralığı (5 sn) + işleme (≤ 2 sn) olur. 25 km/sa'te bu ~50 m eder.
  - Bağlantı kopukken sunucu kuralı hiç uygulanamaz.
- **Karar:**
  - Bölge seti, kalıcı bir MQTT konusu üzerinden cihazlara dağıtılır ve cihaz kuralı anında uygular.
  - Sunucu aynı kuralı bağımsız değerlendirir. Gerekirse süreli hız komutu gönderir ve ihlali kaydeder.
  - Geçerli hız sınırı, iki kaynağın küçük olanıdır (§6.3).
  - Bölge seti, cihaz protokolünün **opsiyonel** özelliğidir (ADR-017). Desteklemeyen cihazda yalnızca sunucu yolu çalışır.
- **Elenen:**
  - *Yalnızca sunucuda:* ~50 m gecikme ve bağlantı kopukken kuralsız sürüş; yasal risk.
  - *Yalnızca cihazda:* Eski set sürümündeki ya da hatalı cihazı fark etmeyiz.
  - *Cihaza tek tek komutla dağıtım:* 3.000 komut, yeni bağlanan cihaz için ayrı mantık. Kalıcı konu bunu kendiliğinden çözer.
- **Bedel:**
  - Set boyutunun bir üst sınırı var.
  - Simülatör bölge değerlendirmesi yapmalı.
  - Gerçek donanımın bunu destekleyip desteklemediği üreticiye bağlı (§11).

### ADR-008 — Redis, türetilmiş okuma modeli olarak kalır
*(2026-12-26'da değişti. Önceki karar "Redis yok; ölçülen ihtiyaç olursa eklenir" idi.)*

- **Bağlam:** Yakındaki araç sorgusu ~3.000 araç üzerinde yapılıyor. Cihaz son durumu yoğun saatte saniyede ~81 güncelleme alıyor. PostgreSQL bu yükü tek başına karşılayabilir; performans Redis'i zorunlu kılmıyor. Ama proje bir öğrenme projesidir ve proje sahibi Redis'i öğrenmek istiyor (04 girişindeki seçim ilkesi gereği bu açıkça yazılır).
- **Karar:** Redis kalır, bugünkü iki işiyle:
  - **Filo:** yakındaki araçlar için GEO indeksi. Redis erişilemezse sorgu PostGIS'e düşer. Açılışta PostgreSQL'den yeniden kurulur.
  - **Cihaz geçidi:** cihazın son durum önbelleği.
- **Kurallar:** Redis'teki her veri türetilmiştir ve PostgreSQL'den yeniden kurulabilir. Tahsis, kiralama ve diğer doğruluk garantileri yalnızca veritabanı kısıtlarıyla sağlanır; Redis kilidi kullanılmaz. İndeks bir okuma ipucudur: kiralama başlatma her zaman veritabanından kontrol eder.
- **Yeni tasarıma uyum:** B4'ten itibaren indekse "müsait" MDS durumundaki değil, **kiralanabilir** araçlar (03 §3.1) girer ve indeks *Araç durumu değişti* ile konum olaylarından güncellenir. Tüketici aracın satırını yeniden okur, böylece tekrar eden ya da sırasız olay sonucu bozmaz.
- **Elenen:** *Yalnızca PostGIS:* Daha az bileşen ve tek doğruluk kaynağı; ölçek için yeterli, ama Redis öğrenme hedefini karşılamaz.
- **Bedel:** İkinci bir kopya, tutarlılık gecikmesi ve bir bileşen daha. Kazanç D4'te ölçülür: aynı yükte PostGIS ile Redis GEO karşılaştırılır.

### ADR-009 — Kimlik doğrulama Keycloak'ta, hesap kuralları core'da
- **Bağlam:**
  - 03 §4'te Kimlik doğrulama "Genel" bir context; genel context'ler için hazır çözüm tercih edilir.
  - Personel rolleri ve ileride SSO gerekiyor.
  - Sözleşme, yaş, telefon ve uygunluk ise alana özgü.
- **Karar:**
  - Giriş, token, refresh ve roller Keycloak'ta. Uygulamalar OIDC Authorization Code + PKCE ile giriş yapar.
  - Core yalnızca token'ı doğrular ve rolleri yetki politikalarına çevirir.
  - Core'daki **Hesap** modülü alana özgü kısmı tutar.
- **Hesap açma akışı:**
  1. Kullanıcı Keycloak'ta kayıt olur.
  2. Core'a ilk kimliği doğrulanmış çağrıda `POST /accounts/me` ile hesap açılır ve *Hesap açıldı* olayı çıkar.
  - Keycloak'tan olay dinlenmez. Böylece core ile Keycloak arasında tek yönlü ve standart (OIDC) bir bağ kalır.
- **Değiştirilebilirlik:** Sahte bir sağlayıcı yazılmaz; bağ OIDC standardıdır. OIDC uyumlu başka bir sağlayıcı yalnızca yapılandırmayla takılır. Testlerde gerçek bir Keycloak konteyneri kullanılır.
- **KVKK:** Kişisel veri iki yerdedir. Silme isteğinde Hesap önce kendi alanlarını anonimleştirir, sonra Keycloak'ın yönetim API'siyle kullanıcıyı siler. İki adım da denetim kaydına yazılır.
- **Yetkinlik etkisi:** Eski "Güvenlik — JWT ve refresh token" kanıtı (kendi token kodumuz) bu kararla ortadan kalkar. Yerine şunlar gelir:
  - OIDC/PKCE entegrasyonu ve token doğrulama
  - Rol → politika yetkilendirmesi ve `403` testleri
  - Rate limiting (`429` testleri)
  - Cihaz kimlik doğrulaması ve ACL (ADR-018)
  - T.C. kimlik no şifreleme ve denetim kaydı
  - Keycloak realm yapılandırmasının koda dökülmesi

  Yetkinlik satırının başlığı "Güvenlik — kimlik ve yetki" olarak güncellenir (5. aşama).
- **Elenen:** *Kendi kimlik sistemimiz (JWT + refresh token rotasyonu):* Güvenlik kodu yazmak ve bakımını yapmak gerekir; "genel context'e hazır çözüm" ilkesine aykırı.
- **Bedel:** Geliştirme ortamı ağırlaşır (bir konteyner daha). Realm ve client yapılandırması koda dökülmeli.

### ADR-010 — Gözlemlenebilirlik: OpenTelemetry
- **Bağlam:** NFR-OBS-01: HTTP → olay → MQTT → onay yolu tek bir izde görülmeli; yasal sürelerin metriği tutulmalı.
- **Karar:**
  - OpenTelemetry (trace, metrik, log).
  - İz bağlamı iş olaylarında taşınır. MQTT 5 cihazlarda user property ile taşınır; MQTT 3.1.1 adaptörlerinde komut kimliği üzerinden eşlenir.
  - Yasal süreler için metrikler: görev son tarihi, U-Net gecikmesi, filo bandı, bölge seti sürüm uyumsuzluğu.
- **Elenen:** Sağlayıcıya özel SDK'lar: sağlayıcı bağımlılığı getirir (NFR-OPS-03).
- **Bedel:** MQTT'de iz yayılımı elle yazılır.

### ADR-011 — Dağıtım: Docker Compose (geliştirme), Kubernetes + Terraform (gösterim)
- **Bağlam:** NFR-OPS-01: tek komutla yerel ortam.
- **Karar:** Geliştirme Docker Compose ile yapılır. Üretim benzeri ortam yerel bir Kubernetes kümesidir (kind). Küme Terraform ile kurulur, uygulama Helm ile dağıtılır.
- **Gerekçe (dürüst):** Bu ölçek için tek bir sanal makine ve Compose da yeterli olabilir. Kubernetes iki nedenle seçildi:
  - Proje sahibinin yetkinlik hedefi.
  - Türkiye'deki yönetilen Kubernetes hizmetlerine taşınabilirlik.

  %99,9 hedefi bu karara dayanmaz (ADR-013).
- **Bedel:** İşletme bilgisi gerektirir. Gerçek bir bulut ortamı gösterilmez.

### ADR-012 — Saklama: veri sınıfına göre
- **Bağlam:** Yasal saklama süreleri doğrulanamadı. KVKK, amaç bitince kişisel verinin silinmesini ya da anonimleştirilmesini ister (periyodik imha). Şikâyet, ters ibraz ve kaza incelemesi aylar sonra gelebilir.
- **Karar:** Her süre ayardan gelir, bir imha işi süresi dolanı uygular. Varsayılanlar:

  | Veri sınıfı | Varsayılan | Süre dolunca |
  |---|---|---|
  | Ham telemetri (DEFAULT partition dahil) | 90 gün | Silinir |
  | Yolculuk güzergâh özeti (FR-RT-11) | 2 yıl | Silinir |
  | Yolculuk kaydı (zaman, ücret, araç) | 10 yıl | Kişisel alanlar anonimleştirilir |
  | Fatura ve ödeme kaydı | 10 yıl | Saklanır |
  | Vaka ve kaza telemetri penceresi | 10 yıl | Kişisel alanlar anonimleştirilir |
  | Hesap (silme isteği ya da hareketsizlik) | İstekte | Anonimleştirilir; finansal kayıt kalır |

  10 yıllık süre Türk Ticaret Kanunu'nun ticari defter ve belgeler için öngördüğü süreye dayanan bir varsayımdır. 2 yıl ters ibraz ve şikâyet pencerelerini kapsaması için seçildi. İkisi de hukukçuya doğrulatılacak (§11).
- **Bedel:** Bir hukukçu görüşü gelince yalnızca ayar değişir.

### ADR-013 — Erişilebilirlik ve yedekleme
- **Bağlam:** NFR-AVL-01 (%99,9, core için tasarım hedefi) ve NFR-AVL-03 (RPO ≤ 5 dk, RTO ≤ 1 saat). Bu projede PostgreSQL, Mosquitto ve RabbitMQ tek kopya çalışıyor.
- **Karar:**
  - **Bu projede ölçülmez.** Hedefin nasıl karşılanacağı operatör için yazılır:
    - PostgreSQL: akış replikasyonlu bir yedek + sürekli WAL arşivi ile zamana dönük kurtarma (PITR). RPO'yu WAL arşivleme aralığı belirler.
    - RabbitMQ: quorum kuyrukları ile 3 düğüm.
    - Mosquitto: tek düğüm kalır. Kesinti, cihaz yeniden bağlanması ve geçidin yeniden gönderimiyle tolere edilir.
    - Core API ve geçit: en az 2 kopya.
  - Zamanlanmış işler çok kopyada güvenlidir (`SKIP LOCKED` ya da advisory lock).
  - Projede gösterilenler:
    - Core API'nin çok kopyada doğru çalıştığı (7.x yük testi).
    - Yedekten geri yükleme betiği.
- **Elenen:** Bu projede tam HA kurmak: ölçeğe ve amaca göre pahalı.
- **Bedel:** %99,9 iddiası bir tasarım iddiasıdır, kanıtlanmış bir ölçüm değildir. 02'de de böyle yazıyor.

### ADR-014 — Uzun işlemler için `202` + durum sorgulama
- **Bağlam:** Kilit açma, provizyon ve cihaz gidiş-dönüşü nedeniyle 1–3 sn sürer.
- **Karar:** `POST /rentals` `202 Accepted` + `Location` döner; istemci `GET /rentals/{id}` ile durumu sorgular. Bitiş de aynı biçimdedir.
- **Elenen:**
  - *HTTP isteğini açık tutmak:* Bağlantı ve iş parçacığı tutar; mobil ağda kopar.
  - *WebSocket/SSE:* İleride eklenebilir; sorgulamanın yerini almaz, üstüne gelir.
- **Bedel:** İstemci sorgulama yapar.

### ADR-015 — Kendi outbox/inbox tablolarımız; konum olayları sürümlü durum aktarımı
- **Bağlam:** İş olaylarında kayıp ve çift etki olmamalı. Konum olayları ise yüksek hacimli ve her biri bir öncekinin yerini alıyor.
- **Karar:**
  - **İş olayları:** Her modülün kendi şemasında outbox ve inbox tablosu var; olay iş verisiyle aynı transaction'da yazılır. Kütüphanenin hazır outbox'ı kullanılmaz. Gerekçeler:
    - Taşıma kütüphanesi değişebilir (ADR-005).
    - Tahsis transaction'ı (ADR-006) modüllerin kendi tablolarını ister.
    - Davranışın açıkça okunması ve test edilmesi istenir.
  - **Konum ve batarya olayları:** Geçit bunları outbox'sız yayınlar. Her olay `(epoch, seq)` sürümü taşır. Tüketici yalnızca elindekinden daha yeni sürümü uygular, inbox kullanmaz. Bir olayın kaybını bir sonraki telafi eder; bitiş anındaki tazelik ADR-016 ile güvenceye alınır.
- **Elenen:**
  - *Kütüphanenin hazır outbox'ı:* Kütüphaneye bağlanır; ADR-006'nın paylaşılan transaction'ı ile uyumu belirsiz.
  - *Konum olaylarını da outbox/inbox'tan geçirmek:* Tasarım payında saniyede binlerce ek satır yazar ve hiçbir garanti eklemez.
- **Bedel:** Outbox aktarıcısı ve inbox temizliği bizim kodumuz. Konum olayları için "en fazla bir kez" kabul edildi.

### ADR-016 — Bitişte iki ayrı süre ve konum tazeliği
- **Bağlam:** Sürücü beklememeli. Çevrimdışı araç açık kalmamalı. Eski konumla bitiş izni sorulmamalı (inceleme K4, K5).
- **Karar:**
  - Kiralamanın bekleme süresi kısa (60 sn). Kilit komutunun teslim süresi uzun (24 saat).
  - "Kilit bekliyor", komut onayına değil telemetrideki kilit durumuna bağlı.
  - Bitişte konum eşikten eskiyse cihazdan anlık konum istenir. Gelmezse bitiş kabul edilir ve işaretlenir (§6.2).
  - *(2026-12-26)* Hareket hâlinde kilit reddi (`moving`) nihai cevap değildir: cihaz bu cevabı hatırlamaz, geçit komutu 5 sn arayla yeniden gönderir ve gönderene olay yayınlamaz. Aynı araca yeni bir kilit açma komutu gelirse bekleyen kilit komutu geri çekilir; gecikmiş bir kilit sıradaki yolculuğu kesemez.
  - *(2026-12-26)* MVP'de anlık konum isteme yoktur: eski konumda bitiş doğrudan kabul edilir ve işaretlenir. En yakın izinli alan, kontrol görevi ve bitişten sonra hareket uyarısı da sonraya kalır.
- **Elenen:**
  - *Tek süre:* Ya sürücüyü bekletir ya da çevrimdışı aracı açık bırakır.
  - *Eski konumda bitişi reddetmek:* Sürücü ödemeye devam eder.
  - *Telefon konumunu izin için kullanmak:* Değiştirilebilir.
- **Bedel:** Konumu doğrulanamamış bitişler kontrol görevi üretir. Bu görevlerin oranı metrik olarak izlenir.

### ADR-017 — Core açık bir cihaz protokolü yayınlar
- **Bağlam:** Tasarım cihazdan şunları bekliyor: `(epoch, seq)`, komut tekilleştirme, kilit durumu, devrilme, çevrimdışı tampon, bölge seti. Hazır IoT modülleri ise çoğu zaman kendi protokolleriyle gelir.
- **Karar:** Core, MQTT 5 tabanlı ve sürümlü bir cihaz protokolü yayınlar (`OESC/Tasarım/device-protocol.md`, uygulama sırasında yazılır). Özellikler iki sınıfa ayrılır:

  | Sınıf | Özellikler | Yoksa |
  |---|---|---|
  | **Zorunlu** | Cihaz başına kimlik bilgisi, `(epoch, seq)`, telemetri (konum + doğruluk, batarya, hız, kilit durumu), komut kimliğiyle tekilleştirme, onay/ret + neden, hareket hâlinde kilidi reddetme, devrilme olayı | Cihaz desteklenmez |
  | **Opsiyonel** | Bölge seti ve set sürümü, çevrimdışı tampon + toplu gönderim, MQTT 5 user property ile iz bağlamı | Sunucu tarafı bölge denetimi · güzergâhta boşluk · iz komut kimliğiyle eşlenir |

  Protokolü farklı olan üretici için cihaz geçidinde bir **adaptör** (ACL) yazılır. MQTT 3.1.1 cihazlar adaptörle desteklenir.
- **Elenen:** *Tek bir üreticinin protokolüne uymak:* Core üreticiye bağlanır.
- **Bedel:** Protokol bir sözleşmedir ve sürümlenmelidir. Gerçek üreticilerin desteği doğrulanmadı (§11).

### ADR-018 — Cihaz kimlik doğrulaması
- **Bağlam:** Gereken: cihaz başına kimlik, kanal bazlı yetki ve iptal (FR-DV-06, NFR-SEC-02).
- **Karar:**
  - İlk sürümde cihaz başına kullanıcı adı + rastgele parola, TLS üzerinden. Parolayı cihaz geçidi üretir ve yalnızca bir kez gösterir; saklanan değer özetlenmiştir.
  - ACL kuralı: cihaz yalnızca kendi konularına yazar.
  - **Seçildi (5. aşama, A1):** Kimlik bilgisi Mosquitto'nun **dinamik güvenlik eklentisiyle** yüklenir; broker yeniden başlatılmaz. Mevcut kod bunu zaten yapıyor (`DynamicSecurityClient`).
  - **Geçiş notu:** Mevcut kod parolayı `HMAC(ProvisioningSecret, vehicleId)` ile türetiyor. Bu, tek sırrın sızması hâlinde tüm cihazların parolasını açar ve tek cihazın parolası yenilenemez. Kod B1'de (cihaz kimliği ve araç eşlemesi) bu karara, yani cihaz başına rastgele parolaya, getirilir.
  - İptal: cihaz değişince ya da hizmetten çıkınca kimlik bilgisi silinir ve oturum kapatılır.
- **Elenen (şimdilik):** *İstemci sertifikası (mTLS):* Daha güçlü, ama bir sertifika otoritesi, yenileme ve iptal listesi gerektirir. Sonraki bir ADR'nin konusudur.
- **Bedel:** Parola tabanlı kimlik, cihazdan sızarsa yenilenmesi gerekir.

### ADR-019 — U-Net gönderimi Core'da, Veri paylaşımı modülünde
- **Bağlam:** U-Net'in istediği veri: konum + yolculuk durumu + sözleşme verisi + seri no/plaka. Bunların çoğu Core'da.
- **Karar:**
  - Veri paylaşımı modülü konum ve yolculuk olaylarını dinler ve kendi kuyruğunu Core DB'de tutar.
  - Sözleşme verisini Hesap'ın denetimli okuma arayüzünden alır.
  - Sıklık kuralı ve park hâlindeki mesafe eşiği bu modüldedir.
- **Elenen:** *Cihaz geçidinde göndermek:* Ham konum orada, ama yolculuk durumu ve sözleşme verisi için geçit Core'a bağımlı olur.
- **Bedel:** Konum olayları outbox'sız olduğundan (ADR-015) nadiren bir 3 dakikalık nokta kaçabilir. Bir sonraki konum 5 sn içinde geldiği için pencere korunur.

### ADR-020 — Test stratejisi
- **Bağlam:** Doğruluk iddiaları (NFR-CON-*) testle kanıtlanmalı. Test, proje sahibinin bir yetkinlik hedefi.
- **Karar:**
  - **Birim:** saf domain (durum makineleri, ücret hesabı, bölge kuralları).
  - **Entegrasyon:** Testcontainers ile gerçek PostgreSQL/PostGIS, RabbitMQ, Mosquitto ve Keycloak; mock yok.
  - **Zor problem testleri:** Çift tahsis yarışı, tekrar/sırasız telemetri, bağlantı kopması, geç onay, eski konumla bitiş. Bu testler silinmez ve atlanmaz.
  - **Mimari testler:** Modül sınırları ve ADR-006'nın tek izinli istisnası.
  - **Uçtan uca:** Simülatörün senaryo sürücüsüyle.
  - **Yük:** k6 ile tasarım payında; sonuçlar bir performans raporunda.
  - **Zaman:** Zaman bağımlı testlerde sahte saat kullanılır, bekleme yoktur.
- **Elenen:** *Altyapıyı mock'lamak:* Asıl hatalar (kısıt, transaction, aracı davranışı) orada.
- **Bedel:** Testler Docker ister ve yavaştır; CI'da kategoriye göre ayrılır.

### ADR-021 — Lisans politikası: iki katman
- **Bağlam:** Repo MIT. Seçilen bazı bileşenlerin lisansı izin verici değil:
  - PostGIS: GPL-2.0+
  - RabbitMQ: MPL-2.0
  - k6: AGPL-3.0
  - Terraform: BUSL-1.1
- **Karar:**
  - **Koda bağlanan kütüphaneler** (NuGet paketleri): MIT, Apache 2.0 ya da BSD. Ticari lisanslı sürümler kullanılmaz: MassTransit ≥ 9, FluentAssertions ≥ 8.
  - **Ayrı süreç olarak çalışan sunucu ve araçlar** (veritabanı, aracılar, Keycloak, k6, Terraform): açık kaynak ya da kaynağı açık olmaları yeterli. Repo bunları dağıtmaz, yalnızca yapılandırmalarını içerir. PostGIS'in kendi SSS'sine göre PostGIS'i kullanan yazılıma GPL geçmez.
  - Lisans kontrolü yeni bağımlılıkla birlikte PR'da yapılır.
- **Bedel:** İki kural akılda tutulmalı. Terraform'un yerine OpenTofu her zaman bir seçenektir.

### ADR-022 — Mevzuat profili
- **Bağlam:** Core "her operatör için" iddiasında. Ama U-Net, UKOME, filo bandı ve T.C. no Türkiye'ye özgü (inceleme S4).
- **Karar:**
  - Alan modeli ülkeden bağımsızdır. Ülkeye özgü olan her şey ([TR] işaretli gereksinimler) bir **mevzuat profili**nde toplanır:
    - Eşik ayarları: yaş, son tarihler, filo bandı, sıklıklar.
    - Adaptörler: U-Net gönderimi, sözleşme verisi alanları, aylık rapor biçimi.
  - Core yalnızca Türkiye profiliyle gelir. Profil sınırı mimari testlerle korunur: [TR] kodu yalnızca profil projesinde olabilir.
- **Elenen:**
  - *"Core Türkiye'ye özeldir" demek:* Daha basit, ama benimseyen geliştirici paydaşını (02 §2) dışarıda bırakır.
  - *Tam çok ülkeli kurulum:* Kapsam dışı (01 §3).
- **Bedel:** Bir proje ve bir arayüz katmanı daha. İkinci bir profil yazılmadıkça sınırın doğruluğu tam kanıtlanmış olmaz.

### ADR-023 — Coğrafi tipler ve metre hesabı
- **Bağlam:** Bölge içerme sorguları ve GBFS çıktısı `geometry` ister. GPS toleransı, en yakın izinli alan ve park mesafe eşiği ise metre ister. SRID 4326 `geometry` derece cinsinden hesaplar. Sorguda `geometry`'yi `geography`'ye çevirmek, `geometry` üzerindeki GiST indeksinin kullanılmasını engeller (inceleme T5).
- **Karar:**
  - Bölgeler `geometry(MultiPolygon, 4326)` olarak saklanır. Yanında `(geom::geography)` üzerinde **ifade GiST indeksi** tutulur.
  - İçerme sorguları `geometry` üzerinde, metre isteyen sorgular `geography` ifadesi üzerinde çalışır. Her ikisi de indeksli.
  - Araç konumu `geography(Point, 4326)`.
  - Kural tek bir yerde yazılıdır. Testler, sorgu planında doğru indeksin kullanıldığını doğrular.
  - Hatırlatma: NTS'de `X = boylam`, `Y = enlem`.
- **Elenen:**
  - *Her şeyi geography yapmak:* Bazı fonksiyonlar (kesişim geometrisi) geography'de sınırlı.
  - *Metrik projeksiyon:* Doğru, ama tek şehre bağlı bir SRID seçmek profil sınırıyla çelişir.
- **Bedel:** İki indeks; sorgularda hangi tipin kullanıldığına dikkat.

### ADR-024 — Ödeme adaptörü sözleşmesi
- **Bağlam:** Inbox, veritabanındaki etkiyi tekilleştirir; sağlayıcıya yapılan çağrıyı tekilleştirmez. Ödeme sağlayıcısı zaman aşımına düşerse sonuç belirsizdir (inceleme G4).
- **Karar:** Her ödeme adaptörü şunları sağlar:
  - Token'la ödeme yöntemi
  - Provizyon, ek provizyon, tahsilat, bırakma, iade
  - Her çağrıda idempotency anahtarı **ya da** işlem durumu sorgusu

  Belirsiz sonuçta yeniden denemeden önce durum sorgulanır. Sahte sağlayıcı bu davranışları (gecikme, zaman aşımı, ret) ayarlanabilir biçimde taklit eder.
- **Bedel:** Bu sözleşmeyi karşılamayan bir sağlayıcı desteklenmez.
- *(2026-12-26)* Tahsilatı mesaj tüketicisi değil, zamanlanmış bir iş yapar. `TripEnded` tüketicisi yalnızca tutarı hesaplayıp ödemeyi "tahsil bekliyor" yapar; iş her denemeden önce sağlayıcıya aynı anahtarla durum sorar ve cevap alamazsa artan aralıklarla yeniden dener. *Elenen:* tüketicide tahsil etmek (mesaj yeniden denemesi sınırlıdır; uzun kesintide tahsilat hata kuyruğunda kalır). *Bedel:* tahsilat en çok bir iş aralığı (1 sn) gecikir.

### ADR-025 — Öğrenme için eklenen teknolojiler ve sırası
*(2026-12-26)*

> Fazlar 2026-12-26'da kaldırıldı. Aşağıdaki teknolojiler MVP'den sonradır; güncel sıra [05 §4](05-reconciliation.md#4-yeni-yol-haritası).

- **Bağlam:** Proje bir öğrenme projesidir; proje sahibi bir sistem tasarımında görülen teknolojileri burada kullanmak istiyor. 02 §4'teki ölçek bunların çoğunu gerektirmiyor.
- **Karar:** Teknolojiler aşama aşama eklenir, hepsi birden değil. Her biri, çözdüğü sorun projede gösterilerek eklenir ve adımın başında kendi tasarım notunu alır.

  | Ne zaman | Teknoloji | Projedeki işi | Adım |
  |---|---|---|---|
  | M1 ile birlikte | OpenTelemetry (kodda var) + Grafana | Bir kiralamanın tüm parçalardan geçişini görmek | B0 |
  | M1'den sonra | SignalR | Haritada canlı araç konumları | T1 |
  | M1'den sonra | API gateway (YARP ya da Nginx) | Tek giriş noktası, yük dengeleme | T2 |
  | M1'den sonra | k6 | İlk yük ölçümü (ayrıntılı analiz D4'te) | T3 |
  | En son | Kubernetes | Dağıtım (ADR-011) | Faz E |
  | En son | TimescaleDB | Konum geçmişi | F1 |
  | En son | Kafka | Telemetri akışı | F2 |
  | İhtiyaç doğarsa | Elasticsearch, S3 uyumlu dosya deposu | Log ve kayıt arama; park fotoğrafları | Adım yok |

- **Diğer kararlarla ilişki:** RabbitMQ iş olayları için kalır (ADR-005); Kafka yalnızca telemetri akışı içindir. F1 gelene kadar telemetri yerleşik partition kullanır (ADR-003). Lisanslar ADR-021'e göre her adımın başında kontrol edilir.
- **Elenen:** *Hepsini aynı anda eklemek:* Hangisinin neyi çözdüğü anlaşılmaz. *Yalnızca ölçeğin gerektirdiğini kullanmak:* Öğrenme hedefini karşılamaz.
- **Bedel:** Gereğinden fazla bileşen, daha ağır bir geliştirme ortamı ve daha uzun yol haritası.

## 8. Kalite senaryoları

| Senaryo | Mekanizma | Gereksinim |
|---|---|---|
| 50 sürücü aynı araca aynı anda basar | Filo tahsisinde kısmi unique indeks, tek transaction; kaybeden `409` | NFR-CON-01 |
| Sürücü ve saha görevlisi aynı araca aynı anda | Aynı tahsis indeksi | FR-OP-03 |
| Kiralama yazılırken süreç çöker | Tahsis + kiralama + outbox tek transaction; yarım iş kalmaz | FR-RT-02 |
| Aynı `Idempotency-Key` ile iki istek aynı anda | Anahtar indeksi ikinciyi bekletir; kayıtlı cevap döner | FR-RT-03 |
| Bakım görevi biter | Tahsisi bırak + bakımda yap tek adımda; araç arada kiralanabilir görünmez | FR-OP-03 |
| Ödeme sağlayıcısı tahsilatta zaman aşımı verir | Durum sorgusu, sonra idempotent yeniden deneme | FR-PY-04 |
| RabbitMQ 5 dk kapalı | İş olayları outbox'ta birikir, aracı gelince boşalır; konum olayları kaybolur, sonraki konum telafi eder | NFR-AVL-02 |
| Cihaz bodrumda, sürücü bitirir | Konum eski → anlık konum istenir → gelmez → bitiş kabul + işaret + kontrol görevi; kilit komutu 24 saat geçitte bekler; telemetri "kilitli" diyene kadar araç kiralanamaz | FR-RT-05, FR-RT-09 |
| Sürücü bitirdikten sonra çevrimdışı araca binmeye devam eder | Geri gelen konumlar → bitişten sonra hareket → uyarı + vaka | FR-RT-10 |
| Cihaz aynı mesajı 3 kez, ters sırada gönderir | `(device_id, epoch, seq, device_ts)` anahtarı; son durum yalnızca daha yeni sıra ile | NFR-CON-02 |
| U-Net 2 saat kapalı | Kuyruk birikir, alarm 7. dakikada çalar, servis gelince gönderilir | FR-RP-02 |
| Yasak bölgeye giren cihazın bağlantısı yok | Cihazdaki bölge seti uygulanır | FR-ZN-03 |
| Cihaz bölge setini desteklemiyor | Sunucu süreli hız komutu gönderir | FR-ZN-03 |
| Core API yeniden dağıtılıyor | Cihaz geçidi mesaj almaya devam eder; iş olayları kuyrukta bekler | ADR-001 |
| Mosquitto çöker | Cihazlar yeniden bağlanır; geçit bekleyen komutları yeniden gönderir | FR-RT-05 |

## 9. Teknoloji yığını özeti

| Alan | Seçim | ADR |
|---|---|---|
| Dil, çalışma zamanı | .NET 10, C# | 002 |
| Uygulama biçimi | Modüler monolit + cihaz geçidi | 001 |
| Veritabanı | PostgreSQL + PostGIS | 003, 023 |
| Türetilmiş okuma modeli, önbellek | Redis (GEO) | 008 |
| Cihaz protokolü | Core cihaz protokolü, MQTT 5, Mosquitto | 004, 017, 018 |
| Olay aracısı | RabbitMQ; taşıma kütüphanesi 5. aşamada | 005, 015 |
| Kimlik doğrulama | Keycloak (OIDC + PKCE) | 009 |
| Gözlemlenebilirlik | OpenTelemetry | 010 |
| Dağıtım | Docker Compose; kind + Terraform + Helm | 011, 013 |
| Test | xUnit, Testcontainers, k6 | 020 |
| İzleme panosu, canlı veri, API girişi (planlı) | Grafana, SignalR, YARP ya da Nginx | 025 |
| En son eklenecekler | TimescaleDB, Kafka | 025 |
| Lisans | İki katmanlı politika | 021 |

## 10. 5. aşamaya devredilenler

Karşılaştırma bu tasarım ile mevcut kod (`ARCHITECTURE.md`, 19 PR) arasında yapılır. Her parça için "kalır / değişir / silinir" kararı verilir, ardından yeni yol haritası yazılır. Ayrıca bakılacaklar:

- **Telemetri tablosu:** Partition ve anahtar zaten doğru kurulmuş (`TelemetryIngestion` migration'ı). Ama anahtarda `vehicle_id` var; `device_id`'ye geçiş gerekiyor (§5).
- **Bölge verisi:** Mevcut kod GBFS'i içe aktarıyor. Yeni tasarımda içe aktarma GeoJSON, GBFS yalnızca dışa yayın.
- **Cihaz kaydı ve ACL:** Mevcut uygulama ADR-018 ile karşılaştırılacak.
- **Kimlik:** Kendi JWT/refresh kodumuz ADR-009 ile değişiyor.
- **Redis:** Mevcut kullanım ADR-008 ile uyumlu mu (2026-12-26'daki değişiklikten sonra: kalıyor).
- **Tahsis:** Çift kiralama garantisi ADR-006 ile Filo'ya taşındı.
- **4.4'te bulunan iki sorun:** Komut ve bekleme sürelerinin ayrılması (ADR-016) ve konum doğruluğunun Filo'da saklanması.
- **Taşıma kütüphanesi kararı** (ADR-005).
- **CLAUDE.md ve ARCHITECTURE.md:** Şu kurallar yeni tasarımla çatışıyor ve güncellenmeli:
  - Redis kuralları (ADR-008).
  - "Durum değişikliği yalnızca olayla" ve "yayın yalnızca outbox ile" kuralları (ADR-006 ve ADR-015 istisnaları).
  - Modül listesi.
  - Lisans kuralı (ADR-021).
  - Yetkinlik tablosu (ADR-009).
  - Karar kayıtları: eski `K` numaraları ile yeni `ADR` numaraları tek bir kayıtta birleştirilmeli; tek doğruluk kaynağı `OESC/Tasarım/` olur.

  Bu güncelleme yapılana kadar her oturum eski kurallara göre çalışır.

## 11. Açık riskler

Doğrulanmadan koda kural olarak geçmeyecek maddeler. Her biri ilgili adım kodlanmadan önce kapanmalı.

| # | Risk | Etkilediği | Kim doğrular | Ne zaman |
|---|---|---|---|---|
| R-01 | Yönetmelik madde numaralarının resmî konsolide metinle karşılaştırılması | 02 §1 | Proje sahibi (mevzuat.gov.tr) | İlk [TR] kuralı kodlanmadan önce |
| R-02 | U-Net web servisinin biçimi | FR-RP-*, ADR-019 | İdare yayını | U-Net adaptörü yazılmadan önce; o zamana kadar sahte adaptör |
| R-03 | Saklama süreleri (10 yıl, 2 yıl) ve KVKK periyodik imha | ADR-012 | Hukukçu | İmha işi yazılmadan önce |
| R-04 | e-Arşiv fatura zorunluluğu ve KDV ayrıntısı | FR-PY-11 | Mali müşavir | Fatura adaptörü yazılmadan önce |
| R-05 | Hazır IoT modüllerinin protokol ve cihazda bölge desteği | ADR-007, ADR-017 | Üretici belgeleri | Cihaz protokolü yayınlanmadan önce |
| R-06 | İBB'nin araç sayısı şartı (1.000) hâlâ geçerli mi | 01 §2 | Proje sahibi | Bilgi amaçlı; tasarımı etkilemez |
| R-07 | Kapasite varsayımları (araç başına yolculuk, raporlama sıklığı) | 02 §4 | Yük testi | Performans adımında |
| R-08 | MassTransit 8'in bakım süresi | ADR-005 | Proje sahibi | 5. aşama |
