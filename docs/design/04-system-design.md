# 04 — Sistem tasarımı

**Aşama:** 4/5 (Vizyon → Gereksinimler → Alan modelleme → **Sistem tasarımı** → Mevcut kodla karşılaştırma)
**Durum:** Taslak, proje sahibinin onayını bekliyor
**Tarih:** 2026-12-14
**Girdi:** [01-vision.md](01-vision.md), [02-requirements.md](02-requirements.md), [03-domain.md](03-domain.md)

Bu aşama 03'teki alan modelini çalışan bir sisteme çevirir: hangi parçalar ayrı çalışır, nasıl konuşurlar, veri nerede durur, hangi teknoloji neden seçildi. Her önemli seçim bir **ADR** (Architecture Decision Record) olarak yazıldı (§7). ADR şunları içerir: bağlam, karar, elenen alternatifler, bedel.

**Seçim ilkesi (01 §6):** Teknoloji gereksinimden çıkar. Bir teknoloji yalnızca proje sahibinin öğrenme hedefi için seçildiyse bu açıkça yazılır.

---

## 1. Mimariyi belirleyen etkenler

02'den bu tasarımı en çok etkileyen gereksinimler şunlar. Hepsinde bir kalite özelliği ve bunu sağlayan mekanizma eşleşmiş durumda.

| Etken | Kaynak | Tasarıma etkisi |
|---|---|---|
| Ölçek küçük: ~120 mesaj/sn, ~360 eşzamanlı yolculuk; tasarım payı 10× | 02 §4 | Dağıtık veritabanı, mikroservis, Kafka gerekmiyor |
| Ekip küçük: 2 backend geliştirici | 01 §2 | Az sayıda dağıtım birimi; işletme yükü düşük |
| Çift kiralama, çift tahsilat, kayıp olay = 0 | NFR-CON-01 | Değişmezler veritabanı kısıtıyla; olaylar outbox ile; tüketiciler idempotent |
| Kesintide veri kaybı yok | NFR-AVL-02, FR-RP-02 | Kalıcı kuyruklar, yeniden deneme, kalıcı MQTT oturumu |
| Yasak bölgede anında yavaşlama, bağlantı yokken bile | FR-ZN-03, yönetmelik 16(10) | Bölge kuralının cihazda da uygulanması (ADR-007) |
| Cihaz mesajları tekrar eder, sırası bozulur | NFR-CON-02 | `(epoch, seq)` ile sıralama; tekilleştirme |
| Veri Türkiye'de, yabancı buluta bağımlılık yok | NFR-OPS-04 | Kendi barındırılabilen açık kaynak bileşenler |
| Sağlayıcı bağımsızlığı | NFR-OPS-03 | Her dış sistemin önünde ACL + sahte uygulama |

## 2. C4 — Seviye 1: Sistem bağlamı

Kim core'la konuşuyor, core kimle konuşuyor?

```mermaid
flowchart TB
    R([Sürücü<br/>mobil uygulama])
    F([Saha görevlisi<br/>saha uygulaması])
    O([Operasyon ve destek<br/>panel])
    DEV([Scooter cihazı])

    CORE[["<b>Open E-Scooter Sharing Core</b><br/>kiralama, filo, bölge, ödeme,<br/>saha operasyonu, veri paylaşımı"]]

    PAY[(Ödeme sağlayıcısı)]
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
    CORE -->|konum, rapor| UNET
    BEL -->|GBFS geofencing_zones| CORE
    CORE -->|doğrulama isteği| AGE
    CORE -->|bildirim| MSG
    PUB -->|GBFS v3| CORE
```

Uygulamalar (sürücü, saha, panel) core'un **dışında**. Core'un sınırı HTTP API ve MQTT protokolü.

## 3. C4 — Seviye 2: Konteynerler

Core hangi ayrı çalışan parçalardan oluşuyor?

```mermaid
flowchart TB
    subgraph Clients["İstemciler"]
        APPS([Uygulamalar])
        DEV([Scooter cihazları])
    end

    subgraph Core["Open E-Scooter Sharing Core"]
        IDP["<b>Kimlik sağlayıcı</b><br/>Keycloak<br/>giriş, token, roller"]
        API["<b>Core API</b><br/>.NET modüler monolit<br/>Kimlik · Filo · Bölgeler · Kiralama<br/>Ödeme · Saha · Olay kaydı<br/>Veri paylaşımı · Bildirim"]
        GW["<b>Cihaz geçidi</b><br/>.NET servis<br/>Cihaz iletişimi context'i"]
        MQ["<b>MQTT aracısı</b><br/>Mosquitto"]
        BUS["<b>Mesaj aracısı</b><br/>RabbitMQ"]
        DB[("<b>Core veritabanı</b><br/>PostgreSQL + PostGIS<br/>context başına şema")]
        TDB[("<b>Telemetri veritabanı</b><br/>PostgreSQL<br/>günlük partition")]
    end

    EXT[(Dış sağlayıcılar<br/>ödeme, U-Net, bildirim, yaş)]

    APPS -->|HTTPS + JWT| API
    APPS -->|OIDC giriş| IDP
    API -->|token doğrulama, JWKS| IDP
    DEV <-->|MQTT 5, cihaz başına kimlik| MQ
    GW <-->|MQTT 5, kalıcı oturum| MQ
    API <-->|integration event'ler, outbox| BUS
    GW <-->|integration event'ler, outbox| BUS
    API --> DB
    GW --> TDB
    API -->|ACL'ler| EXT
```

| Konteyner | Sorumluluğu | Neden ayrı |
|---|---|---|
| **Core API** | 03'teki 9 context, her biri bir modül | Tek dağıtım birimi; modül sınırları derleme ve testle korunur (ADR-001) |
| **Cihaz geçidi** | Cihaz iletişimi context'i: telemetri, tekrar/sıra, bağlantı takibi, komut teslimi | Yük profili ve dağıtım döngüsü farklı. Core API yeniden başlarken cihaz mesajları alınmaya devam eder (ADR-001) |
| **MQTT aracısı** | Cihaz bağlantıları, kalıcı oturum, LWT, kanal ACL'si | Cihaz protokolü (ADR-004) |
| **Mesaj aracısı** | Context'ler ve iki servis arası olaylar | Teslim garantisi, yeniden deneme (ADR-005) |
| **Core veritabanı** | Context başına bir şema; şemalar arası FK yok | Tek küme, işletmesi basit (ADR-003) |
| **Telemetri veritabanı** | Ham telemetri geçmişi, cihaz son durumu, komutlar | Yazma yükü ve saklama politikası farklı (ADR-003) |
| **Kimlik sağlayıcı** | Giriş, token, rol, personel hesapları | Kimlik "Genel" bir context; hazır çözüm (ADR-009) |

**Geliştirme ortamında ayrıca:** scooter **simülatörü** (cihaz davranışını taklit eder), Mailpit (sahte e-posta), sahte ödeme ve sahte U-Net sağlayıcıları.

## 4. Konuşma biçimleri

| Etkileşim | Biçim | Neden |
|---|---|---|
| Uygulama → core | REST/JSON, OpenAPI, RFC 9457 hata gövdesi | Standart, araç desteği bol |
| Uzun süren işlem (kilit açma 1–3 sn) | `202 Accepted` + durum sorgulama | Cihazı beklerken HTTP isteği açık tutulmaz (NFR-PERF-01) |
| Durum değiştiren `POST` | `Idempotency-Key` başlığı | Ağ tekrarı ikinci kiralama yaratmaz (FR-RT-03) |
| Modül → modül, **okuma** | Süreç içi arayüz çağrısı | Ucuz, tutarlı; aynı süreç |
| Modül → modül, **durum değişikliği** | Integration event, outbox üzerinden | Gevşek bağ, kayıpsız teslim (NFR-CON-01) |
| **İstisna: araç tahsisi** | Süreç içi senkron komut (`IFleetAllocation`) | Değişmez Filo'da; sürücüye anında `409` (ADR-006) |
| Core API ↔ Cihaz geçidi | Integration event (RabbitMQ) | Ayrı süreçler; teslim garantisi |
| Cihaz geçidi ↔ cihaz | MQTT 5, QoS 1, kalıcı oturum | Çevrimdışı cihaza kilit komutu bekler (FR-RT-05) |

**Teslim garantisi:**
- Her olay, iş verisiyle **aynı transaction'da** outbox tablosuna yazılır. Ayrı bir işlem outbox'ı aracıya taşır.
- Her tüketici, işlediği olayı inbox tablosunda tutar. Aynı olay ikinci kez gelirse atlar.
- Sonuç: olay en az bir kez teslim edilir, etkisi bir kez uygulanır.

## 5. Veri

| Context | Nerede | Önemli kısıtlar ve yapılar |
|---|---|---|
| Kimlik (Keycloak) | Keycloak'ın kendi şeması | — |
| Kimlik (core modülü) | `accounts` şeması | Sözleşme onayı (sürüm, zaman), yaş durumu, uygunluk; T.C. kimlik no uygulama katmanında şifreli (NFR-SEC-03) |
| Filo | `fleet` şeması | **Tahsis tablosu: araç başına en fazla bir aktif tahsis (kısmi unique indeks)**; konum için PostGIS `geography` + GiST indeksi |
| Bölgeler | `geofencing` şeması | Bölge seti sürümlü, yayınlanan set salt okunur; `geometry(MultiPolygon, 4326)` + GiST |
| Kiralama | `rentals` şeması | Kullanıcı başına tek açık kiralama (kısmi unique indeks); idempotency anahtarı aynı transaction'da |
| Ödeme | `billing` şeması | Tahsilat başına idempotency anahtarı (unique); tutarlar `long` minor birim |
| Saha | `field_ops` şeması | Araç başına türünde tek açık görev (kısmi unique indeks); `due_by` indeksli |
| Olay kaydı | `incidents` şeması | — |
| Veri paylaşımı | `data_sharing` şeması | U-Net gönderim kuyruğu (durum, deneme sayısı, gecikme) |
| Bildirim | `notifications` şeması | Gönderim kaydı |
| Cihaz iletişimi | Telemetri veritabanı | `telemetry_points` günlük partition'lı; `(device_id, epoch, seq)` birincil anahtar = tekilleştirme; cihaz son durumu; komut tablosu |

**Saklama (NFR-OPS-02):** Yasal saklama süresi doğrulanamadı. Varsayılanlar ayardan gelir:
- Ham telemetri **90 gün**. Eski günün partition'ı tek komutla silinir.
- Yolculuk, ödeme ve olay kayıtları **10 yıl** (Türk Ticaret Kanunu'nun genel saklama süresine göre varsayım; doğrulanacak).
- KVKK silme isteğinde kişisel alanlar anonimleştirilir, finansal kayıt kalır.

**Redis yok (ADR-008).** 02 §4'teki ölçekte yakındaki araç sorgusu PostGIS + GiST ile, cihaz son durumu PostgreSQL ile karşılanır. Önbellek ancak yük testinde ölçülen bir ihtiyaç çıkarsa eklenir.

## 6. Kritik akışlar

### 6.1 Kiralama başlatma (FR-RT-01…03, ADR-006)

```mermaid
sequenceDiagram
    autonumber
    actor U as Sürücü
    participant R as Kiralama
    participant A as Kimlik
    participant F as Filo
    participant G as Bölgeler
    participant B as Ödeme
    participant D as Cihaz geçidi
    participant S as Scooter

    U->>R: POST /rentals (Idempotency-Key)
    R->>A: Kiralamaya uygun mu? (okuma)
    R->>G: Başlangıç izinli mi? (okuma)
    R->>F: Tahsis et (senkron komut)
    F-->>R: Tahsis edildi / 409 araç dolu
    R->>R: Kiralama kaydı + outbox (tek transaction)
    R-->>U: 202 {rentalId}
    R--)B: Kiralama istendi
    B--)R: Provizyon alındı
    R--)D: Komut istendi: kilit aç
    D->>S: MQTT QoS 1
    S->>D: onay
    D--)R: Komut onaylandı
    R->>R: Yolculuk başladı
    U->>R: GET /rentals/{id} → active
```

**3. ve 6. adım arasında süreç çökerse:** Tahsis kaydı Filo'da kalır ama kiralama yazılmamıştır. Bunun için tahsis bir **kira süresiyle** (lease) oluşur. Sahibi kiralamayı yazınca tahsisi onaylar. Onaylanmayan tahsis, süresi dolunca (varsayılan 30 sn) kendiliğinden düşer.

### 6.2 Yolculuk bitirme (FR-RT-04, FR-RT-05, FR-ZN-05, FR-ZN-06)

1. `POST /rentals/{id}/end`. Kiralama aracın son konumunu ve doğruluk bilgisini Filo'dan okur, Bölgeler'e bitiş izni sorar (GPS toleransıyla). İzin yoksa `422` döner: neden + en yakın izinli alan.
2. **Bitiş anı bu an olarak sabitlenir.** Ücret bu ana göre hesaplanır.
3. Kilit komutu gider. Komutun **teslim süresi uzundur** (varsayılan 24 saat). Böylece cihaz geri gelince kilitlenir.
4. Kiralamanın **kendi bekleme süresi kısadır** (varsayılan 60 sn). Bu süre içinde onay gelirse yolculuk *bitti* olur. Gelmezse *çevrimdışı bitti* olur. İki durumda da ücret kesilir ve tahsis bırakılır.
5. Çevrimdışı bitişte araç Filo'da "kilit bekliyor" olarak işaretlenir ve kiralanamaz. Cihazın kilit onayı gelince işaret kalkar.

**Neden iki ayrı süre:** Komutun teslim süresi cihazın ne kadar süre sonra bile kilitlenmesi gerektiğini belirler. Kiralamanın bekleme süresi ise sürücünün ne kadar beklediğini. İkisini tek bir süreye bağlamak ya sürücüyü bekletir ya da çevrimdışı aracı açık bırakır.

### 6.3 Yolculuk sırasında bölge (FR-ZN-03, ADR-007)

1. **Cihazda:** Yürürlükteki bölge seti cihaza indirilir (`sync_zones` komutu, set sürümüyle). Cihaz, yaklaşma uyarısını ve kademeli yavaşlamayı **kendi konumuna göre, anında** uygular. Bağlantı kopsa da uygulamaya devam eder.
2. **Sunucuda:** Bölgeler modülü, gelen konumlarla aynı kuralı bağımsız olarak değerlendirir. Cihaz kuralı uygulamamışsa (eski set sürümü, desteklenmeyen cihaz) `set_speed_limit` komutu gönderir. İhlali de metrik ve log olarak kaydeder.
3. Cihaz her telemetride yürürlükteki **set sürümünü** bildirir. Eski sürümdeki cihaza yeni set yeniden gönderilir.

### 6.4 Saha görevi (FR-OP-01…05)

1. Politika olayı dinler (ör. *batarya değişti*). Koşul tutarsa görev açılır. Araç başına türünde tek açık görev olabilir; bunu unique indeks korur.
2. Saha görevlisi görevi **üstlenince** Filo'dan tahsis alır (ADR-006). Böylece araç kiralanamaz.
3. Görev tamamlanınca tahsis bırakılır ve sonuca göre aracın hizmet durumu değişir.
4. Zamanlayıcı son tarihi yaklaşan ve geçen görevleri bulur, uyarı olayı yayınlar. Görev başına bu olay bir kez yayınlanır.

### 6.5 U-Net bildirimi (FR-RP-01, FR-RP-02)

1. Veri paylaşımı modülü konum ve yolculuk olaylarını dinler. Sıklık kuralını uygular ve gönderilecek kaydı **kendi kuyruk tablosuna** yazar.
2. Gönderici kuyruğu sırayla işler. Hata alırsa artan aralıklarla yeniden dener.
3. "En eski gönderilmemiş kaydın yaşı" metrik olarak yayınlanır. Yasal pencere (10 dk) aşılmadan önce alarm verir.

## 7. Kararlar (ADR)

### ADR-001 — Modüler monolit + ayrı cihaz geçidi
- **Bağlam:** 10 context, 2 backend geliştirici, küçük ölçek (02 §4). Cihaz iletişimi diğerlerinden farklı: sürekli mesaj alır, iş kuralı az, kesintiye hassas.
- **Karar:** 9 context tek bir süreçte, modül olarak çalışır. Cihaz iletişimi ayrı bir servistir. Modül sınırları mimari testlerle korunur.
- **Elenen:**
  - *Context başına mikroservis:* 2 kişiyle 10 servisi dağıtmak, izlemek ve sürümlemek işletme yükünü katlar; ölçek bunu istemiyor.
  - *Tek monolit (cihaz geçidi dahil):* Her iş kodu dağıtımında MQTT bağlantısı düşer, yük artışı API'yi etkiler.
- **Bedel:** Modüller aynı süreçte. Bir modülün bellek sızıntısı hepsini etkiler. Bir modülü ayırmak gerekirse sınırlar hazır, ama iş yine de gerekir.

### ADR-002 — .NET
- **Bağlam:** Gereksinimlerin hiçbiri belirli bir dili zorunlu kılmıyor.
- **Karar:** .NET (C#).
- **Gerekçe:** Proje sahibinin uzmanlığı ve yetkinlik hedefi. Ayrıca güçlü tip sistemi, olgun EF Core + Npgsql + PostGIS desteği, MQTT ve OpenTelemetry kütüphaneleri.
- **Elenen:** Go (cihaz geçidi için uygun, ama iki dil iki ekip yükü getirir), Java/Kotlin (benzer, ekipte uzmanlık yok).
- **Bedel:** Yok denecek kadar az; açıkça "ekibin dili" kararı.

### ADR-003 — PostgreSQL + PostGIS; iki veritabanı
- **Bağlam:** Coğrafi sorgular (bölge, yakındaki araç), güçlü kısıtlar (NFR-CON-01), Türkiye'de kendi barındırma (NFR-OPS-04), saniyede ~1.200 yazma (tasarım payı).
- **Karar:** PostgreSQL + PostGIS. Core için tek veritabanı, context başına şema. Telemetri için ayrı veritabanı, günlük partition.
- **Elenen:**
  - *Context başına ayrı veritabanı sunucusu:* Ölçek bunu istemiyor; şema ayrımı ve şemalar arası FK yasağı aynı sınırı sağlıyor.
  - *Zaman serisi veritabanı (InfluxDB, TimescaleDB eklentisi):* Bu yük yerleşik partition ile karşılanıyor; yeni bir bileşen eklemek gerekmiyor.
  - *MongoDB:* Kısıt ve transaction ihtiyacı ilişkisel modelde daha doğal.
- **Bedel:** Telemetri veritabanı büyür (~10 milyon satır/gün). Partition silmeyle yönetilir.

### ADR-004 — MQTT 5 + Mosquitto
- **Bağlam:** Mobil ağdaki cihazlar; çevrimdışı cihaza komutun beklemesi (FR-RT-05); bağlantı kopmasının algılanması (FR-DV-04); cihaz başına yetki (FR-DV-06).
- **Karar:** MQTT 5, QoS 1, kalıcı oturum, LWT. Aracı olarak Mosquitto.
- **Elenen:**
  - *HTTP polling:* Cihaza komut iletmek gecikmeli ve pil tüketimi yüksek.
  - *WebSocket + kendi protokolümüz:* Kalıcı oturum, LWT ve QoS'u yeniden icat etmek gerekir.
  - *Kümelenebilen bir aracı:* 3.000 cihazın 10 katı tek Mosquitto ile karşılanır. Gerekirse protokol aynı kaldığı için aracı değiştirilebilir.
- **Bedel:** Mosquitto tek düğüm, yani aracı yeniden başlarken cihazlar kısa süre kopar. LWT ve kalıcı oturum bunu tolere eder.

### ADR-005 — RabbitMQ + outbox/inbox
- **Bağlam:** İki süreç arası ve modüller arası olaylar; kayıp ve çift işleme yok (NFR-CON-01).
- **Karar:** RabbitMQ, MassTransit **8.x** ile (v9 ticari lisanslı). Kendi outbox/inbox tablolarımız.
- **Elenen:**
  - *Kafka:* Olay geçmişini yeniden oynatma ihtiyacı yok, ölçek küçük; işletmesi ağır.
  - *Yalnızca süreç içi olaylar:* Cihaz geçidi ayrı süreç; ayrıca modüller arası kalıcılık gerekiyor.
  - *Olay iletimi için MQTT:* Cihaz protokolü ile iş olaylarını karıştırır.
- **Bedel:** İşletilecek bir bileşen daha. MassTransit 8'in destek süresi sınırlı; ileride ya kendi ince katmanımız ya da başka bir kütüphane.

### ADR-006 — Araç tahsisi: Filo'da, senkron komut ve lease ile
- **Bağlam:** 03 §3.1: "araç aynı anda tek sahibe ait" değişmezi Filo'da. Kiralama ve saha aracı Filo'dan almalı. Genel kural ise "modüller arası durum değişikliği yalnızca olayla".
- **Karar:** Tahsis, bu kuralın **tek istisnası**. Süreç içi senkron bir komut olarak çalışır. Değişmezi Filo'daki kısmi unique indeks korur. Tahsis bir lease ile oluşur ve sahibi onaylamazsa düşer.
- **Elenen:** *Olayla tahsis (komut + cevap mesajı):* Kurala uyar, ama sürücü "araç dolu" cevabını kiralama kaydedildikten sonra, sorgulayarak öğrenir. Ayrıca her reddedilen istek için bir kiralama kaydı ve telafi gerekir.
- **Bedel:** Kiralama ve saha, Filo modülü çalışmadan araç alamaz. Aynı süreçte oldukları için bu kabul edilebilir. Lease süresi kadar "hayalet tahsis" görülebilir.

### ADR-007 — Bölge kuralı cihazda uygulanır, sunucu denetler
- **Bağlam:** Yönetmelik 16(10): yaklaşınca uyarı, girince kademeli 6 km/sa'e düşüş. Sadece sunucuda değerlendirmenin gecikmesi = telemetri aralığı (5 sn) + işleme (≤ 2 sn). 25 km/sa'te bu ~50 m eder. Bağlantı kopukken hiç uygulanmaz.
- **Karar:** Bölge seti cihaza indirilir, cihaz anında uygular. Sunucu aynı kuralı bağımsız değerlendirir. Gerekirse hız komutu gönderir ve ihlali kaydeder.
- **Elenen:**
  - *Yalnızca sunucuda:* ~50 m gecikme, bağlantı kopukken kuralsız sürüş; yasal risk.
  - *Yalnızca cihazda:* Eski set sürümündeki ya da hatalı cihazı fark etmeyiz.
- **Bedel:** Cihaz protokolüne bir komut (`sync_zones`) ve set sürümü alanı eklenir. Simülatör bölge değerlendirmesi yapmalı. Gerçek donanımın bunu destekleyip desteklemediği üreticiye bağlı; desteklemeyen cihazda sunucu yolu tek başına çalışır.

### ADR-008 — Redis yok, ölçülen ihtiyaç olursa eklenir
- **Bağlam:** Yakındaki araç sorgusu ~3.000 araç üzerinde. Cihaz son durumu saniyede ~120 güncelleme.
- **Karar:** Başlangıçta önbellek yok. PostGIS GiST indeksi ve PostgreSQL yeterli. Yük testinde (tasarım payı) bir eşik aşılırsa önbellek bir ADR ile eklenir.
- **Elenen:** *Redis GEO + son durum hash'i:* Hızlı, ama ikinci bir doğruluk kaynağı, tutarlılık sorunu ve bir bileşen daha getirir; ihtiyaç ölçülmedi.
- **Bedel:** Yük testi bir ihtiyaç gösterirse sonradan eklenir. Bu bilinçli: "önce ölç, sonra ekle".

### ADR-009 — Kimlik doğrulama Keycloak'ta, hesap kuralları core'da
- **Bağlam:** 03 §4: Kimlik "Genel" bir context; hazır çözüm tercih edilir. Personel için rol ve ileride SSO gerekir. Sözleşme, yaş ve uygunluk ise alana özgü.
- **Karar:** Giriş, token, refresh, roller Keycloak'ta (OIDC). Core'daki **Hesap** modülü yalnızca alana özgü kısmı tutar: sözleşme onayı, yaş durumu, kiralamaya uygunluk.
- **Elenen:** *Kendi kimlik sistemimiz (JWT + refresh token rotasyonu):* Güvenlik kodu yazmak ve bakımını yapmak gerekir; "genel context'e hazır çözüm" ilkesine aykırı.
- **Bedel:** Geliştirme ortamı ağırlaşır (bir konteyner daha). Keycloak yapılandırması (realm, client) koda dökülmeli.

### ADR-010 — Gözlemlenebilirlik: OpenTelemetry
- **Bağlam:** NFR-OBS-01: tek iz boyunca HTTP → olay → MQTT → onay; yasal sürelerin metriği.
- **Karar:** OpenTelemetry (trace, metrik, log). İz bağlamı integration event'lerde ve MQTT 5 user property'lerinde taşınır. Yasal süreler için metrikler: görev son tarihi, U-Net gecikmesi, filo bandı.
- **Elenen:** Sağlayıcıya özel SDK'lar: sağlayıcı bağımlılığı getirir (NFR-OPS-03).
- **Bedel:** MQTT'de iz yayılımını elle yazmak gerekir.

### ADR-011 — Dağıtım: Docker Compose (geliştirme), Kubernetes + Terraform (gösterim)
- **Bağlam:** NFR-OPS-01: tek komutla yerel ortam. NFR-AVL-01: %99,9 için kesintisiz dağıtım.
- **Karar:** Geliştirme Docker Compose ile yapılır. Üretim benzeri ortam yerel bir Kubernetes kümesidir (kind), Terraform ile kurulur ve Helm ile dağıtılır.
- **Gerekçe (dürüst):** Bu ölçek için tek bir sanal makine ve Compose da yeterli olabilir. Kubernetes iki nedenle seçildi:
  - Proje sahibinin yetkinlik hedefi.
  - Türkiye'deki yönetilen Kubernetes hizmetlerine taşınabilirlik.
- **Bedel:** İşletme bilgisi gerektirir. Gerçek bir bulut ortamı gösterilmez.

### ADR-012 — Saklama varsayılanları ayarlanabilir
- **Bağlam:** Yasal saklama süreleri doğrulanamadı (02 §1).
- **Karar:** Ham telemetri 90 gün, iş kayıtları 10 yıl. İkisi de ayardan gelir. KVKK silme isteğinde kişisel alanlar anonimleştirilir.
- **Bedel:** Bir hukukçu görüşü gelince varsayılanlar değişebilir; kod değişmez.

## 8. Kalite senaryoları: hangi mekanizma neyi karşılıyor

| Senaryo | Mekanizma | Gereksinim |
|---|---|---|
| 50 sürücü aynı araca aynı anda basar | Filo tahsisinde kısmi unique indeks; kaybeden `409` | NFR-CON-01 |
| Sürücü ve saha görevlisi aynı araca aynı anda | Aynı tahsis indeksi | FR-OP-03 |
| Ödeme sağlayıcısı tahsilat sırasında zaman aşımı verir | Tahsilat idempotency anahtarı ile tekrar; çift çekim yok | FR-PY-04 |
| RabbitMQ 5 dk kapalı | Outbox birikir, aracı gelince boşalır; iş akışı yavaşlar ama veri kaybolmaz | NFR-AVL-02 |
| Cihaz bodrumda, sürücü bitirir | Bitiş anı sabit; 60 sn sonra çevrimdışı bitiş; kilit komutu 24 saat bekler | FR-RT-05 |
| Cihaz aynı mesajı 3 kez, ters sırada gönderir | `(device_id, epoch, seq)` birincil anahtar; son durum yalnızca daha yeni sıra ile | NFR-CON-02 |
| U-Net 2 saat kapalı | Kuyruk birikir, alarm 10 dk'da çalar, servis gelince gönderilir | FR-RP-02 |
| Yasak bölgeye giren cihazın bağlantısı yok | Cihazdaki bölge seti uygulanır | FR-ZN-03 |
| Core API yeniden dağıtılıyor | Cihaz geçidi mesaj almaya devam eder; olaylar kuyrukta bekler | ADR-001 |

## 9. Teknoloji yığını özeti

| Alan | Seçim | ADR |
|---|---|---|
| Dil, çalışma zamanı | .NET 10, C# | 002 |
| Uygulama biçimi | Modüler monolit + cihaz geçidi | 001 |
| Veritabanı | PostgreSQL + PostGIS | 003 |
| Cihaz protokolü | MQTT 5, Mosquitto | 004 |
| Olay aracısı | RabbitMQ, MassTransit 8.x | 005 |
| Kimlik | Keycloak (OIDC) | 009 |
| Gözlemlenebilirlik | OpenTelemetry | 010 |
| Dağıtım | Docker Compose; kind + Terraform + Helm | 011 |
| Test | xUnit, Testcontainers (gerçek konteyner), k6 (yük) | — |

Lisanslar: Repo MIT. Bağımlılıklar MIT, Apache 2.0, BSD ya da EPL uyumlu olmalı. MassTransit 9 ve FluentAssertions 8 ticari lisanslı olduğu için kullanılmaz.

## 10. 5. aşamaya devredilenler

- Bu tasarım ile mevcut kod (`ARCHITECTURE.md`, 19 PR) karşılaştırılacak.
- Her parça için "kalır / değişir / silinir" kararı verilecek.
- Yeni yol haritası yazılacak.
- 4.4 sırasında bulunan iki sorun bu tasarımda çözüldü ve karşılaştırmada kontrol edilecek:
  - Kilit komutunun teslim süresi ile kiralamanın bekleme süresi ayrıldı (§6.2).
  - Konum doğruluğu Filo'da saklanıyor (§6.2 adım 1).
