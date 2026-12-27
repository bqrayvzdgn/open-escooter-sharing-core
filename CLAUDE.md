# CLAUDE.md — Open E-Scooter Sharing Core kodlama kuralları

Bu dosya, bu repoda çalışan Claude'un (ve her katkıcının) uyması gereken kuralları içerir.
Tasarımın tek doğruluk kaynağı **[OESC/design/](OESC/design/01-vision.md)** (01 → 05; kararlar 04 §7'de ADR, yol haritası 05 §4). [ARCHITECTURE.md](OESC/history/ARCHITECTURE.md) artık **tarihçedir**: mevcut kodun bugünkü hâlini ve eski K kararlarını açıklar; çatışmada `OESC/design/` kazanır.

Projenin bilgi deposu **[OESC/](OESC/home.md)** (Obsidian vault). Yeni doküman, not ve karar oraya yazılır; kök dizine ya da yeni bir `docs/` klasörüne doküman eklenmez. Claude ve GitHub'ın kök dizinde aradığı dosyalar (bu dosya, README, CONTRIBUTING vb.) yerinde kalır.

## Proje özeti
**Open E-Scooter Sharing Core** — elektrikli scooter paylaşımı için açık kaynak bir çekirdek: her operatörün ihtiyaç duyduğu backend domain'i; uygulamalar ve gerçek sağlayıcılar etrafına takılır. .NET 10, modüler monolit + ayrı cihaz iletişimi servisi (`Telemetry`, MQTT) + `Simulator`. Hedef context'ler (03 §4): Hesap, Filo, Cihaz iletişimi, Bölgeler, Kiralama, Ödeme, Saha operasyonu, Vaka, Veri paylaşımı, Bildirim; kimlik doğrulama Keycloak'ta (ADR-009). Kodda bugün: `Identity` (A5'te Hesap olur), `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications` + `Telemetry`. PostgreSQL/PostGIS, RabbitMQ (MassTransit 8.x), Mosquitto (MQTTnet), OpenTelemetry, Testcontainers. Redis türetilmiş okuma modeli olarak kullanılır (ADR-008).

## Komutlar
```bash
docker compose -f deploy/docker-compose.yml up -d          # altyapı
docker compose -f deploy/docker-compose.yml --profile demo up   # her şey + simülatör
dotnet build                                               # uyarısız geçmeli
dotnet test                                                # Docker gerekir (Testcontainers)
dotnet test --filter "Category!=EndToEnd"                  # hızlı döngü
dotnet tool restore                                        # dotnet-ef yerel araç olarak sabitlenmiş (dotnet-tools.json)
dotnet ef migrations add <Name> -p src/Modules/<M>/EScooterSharing.Modules.<M> -c <M>DbContext -o Infrastructure/Migrations
```
EF üretilen migration sınıfını `public` bırakır; mimari test ("modülde tek public tip") bunu reddeder, o yüzden sınıfı `internal` yap.
Arayüzler: Swagger `:8080/swagger`, Aspire Dashboard `:18888`, RabbitMQ `:15672`, Mailpit `:8025`.

## Çalışma şekli (Claude için)
1. `OESC/design/05-reconciliation.md` §4'teki **iş listesini** izle. Faz ve kilometre taşı ayrımı yok; şu anki hedef **MVP** (§4 "MVP"), kalan işler MVP'den sonra aynı listeden sürer. Her adım tek PR; bir adımı bitirmeden diğerine başlama, adım bitince dur ve özetle. Her adımın başında dokunacağın kodu proje sahibiyle uçtan uca incele. Listedeki parantez içi kodlar (A3, B4, C3…) bu dosyada ve `OESC/design/`'da geçen eski adım kodlarıdır.
2. Mimariden sapman gerekiyorsa önce sor; onaylanırsa **aynı PR'da** `OESC/design/04-system-design.md` §7'ye yeni ADR ekle (bağlam / karar / elenen / bedel) ya da mevcut ADR'yi güncelle.
3. Proje sahibi MQTT, PostGIS, OpenTelemetry, Testcontainers, k6, Kubernetes, Terraform ve Keycloak/OIDC'de yeni ve kodu tamamen anlamak istiyor. Her adımın sonunda kısa bir "ne yapıldı / neden / hangi dosyalara bakmalı" özeti yaz; bu teknolojileri ilk kullandığın yerde koda kısa bir açıklayıcı yorum ekle.
4. Projenin ikinci amacı proje sahibinin yetkinlik eksiklerini kapatmak (`OESC/design/competency.md`, K18). Her adımın özetine bir **"Yetkinlik"** satırı ekle: hangi satırı ilerletti, kanıtı hangi test/dosya. Adım birleşince tablodaki "Durum" sütununu aynı PR'da güncelle. Bir alanı "kanıtlandı" saymak için kod + test + doküman gerekir; sadece paket eklemek sayılmaz.
5. Bir adım "bitti" sayılmadan önce: `dotnet build` uyarısız, ilgili testler yeşil, mimari testler yeşil.
6. Yeni NuGet paketi (veya Helm chart, Terraform provider) eklemeden önce gerekçesini PR açıklamasına yaz; lisansını kontrol et (aşağıya bak).
7. Emin olmadığın bir domain kuralında (MDS geçişi, GBFS alanı) uydurma; spesifikasyona bak veya sor.

## AI-DLC
Yeni geliştirme işleri [AI-DLC](https://github.com/awslabs/aidlc-workflows) akışıyla yürür: repoda açılmış bir Claude Code oturumunda `/aidlc <iş tanımı>`. Motor `.claude/` altındadır (2.12.0, MIT-0, Bun 1.4.4+ gerekir; elle düzenlenmez), proje kuralları `aidlc/spaces/default/memory/project.md`'dedir.
- `.claude/settings.json`'dan AI-DLC'nin dosya düzenleme, Task ve WebSearch için hazır verdiği izinler çıkarıldı (`.claude/CLAUDE.md` hâlâ onlardan söz eder); güncellemede geri eklenmez.
- Bu dosyadaki kurallar AI-DLC'nin varsayılanlarından önce gelir.
- `aidlc/` işin çalışma kaydıdır ve "kök dizine doküman eklenmez" kuralının tek istisnasıdır. Kalıcı kararlar yine `OESC/design/`'a yazılır.
- AI-DLC kapılarını yalnızca proje sahibi onaylar; hook'lar taklit edilmez, elle çalıştırılmaz.

## Mimari kurallar (ihlal = CI kırılır)
- Bir modül yalnızca `BuildingBlocks.*` ve **diğer modüllerin `.Contracts` projelerine** referans verebilir. Başka bir modülün implementasyon projesine referans **yasak**.
- `EScooterSharing.Telemetry` monolitin hiçbir projesine referans vermez; sadece `BuildingBlocks` ve `Telemetry.Contracts`.
- Modül içindeki her tip `internal`. Public olanlar: `.Contracts` içerikleri ve modül kayıt sınıfı (`FleetModule`).
- Her modülün kendi `DbContext`'i ve kendi şeması var. Başka modülün şemasına **SQL ile bile** erişme. Şemalar arası FK yok, sadece ID.
- Durum değiştiren modüller arası iletişim yalnızca integration event ile. Public arayüzler (`I<Module>ModuleApi`) sadece okuma içindir. **Tek istisna (ADR-006):** Filo'nun tahsis komutları çağıranın veritabanı transaction'ına katılır; yalnızca Kiralama ve Saha kullanır, mimari testte açıkça izinlidir. Başka istisna yalnızca yeni ADR ile.
- İş olaylarının yayını **yalnızca Outbox** üzerinden. Handler/endpoint içinde `IPublishEndpoint.Publish`/`Send` çağırmak yasak. **İstisna (ADR-015):** konum ve batarya olayları cihaz geçidinden outbox'sız, `(epoch, seq)` sürümüyle yayınlanır; tüketici inbox kullanmaz, yalnızca daha yeni sürümü uygular (kodda B2 ile gelir).
- Her integration event tüketicisi Inbox ile idempotenttir. Yeni tüketici yazarken "bu mesaj iki kez gelirse ne olur?" sorusunu testle cevapla.
- Monolit MQTT'ye bağlanmaz. Cihaza komut = `DeviceCommandRequested` eventi.
- Redis'teki veri türetilmiştir (ADR-008); tek doğruluk kaynağı olarak kullanılmaz ve PostgreSQL'den yeniden kurulabilir. Doğruluk garantisi (ör. çift tahsis) veritabanı kısıtıyla sağlanır.
- Mevzuat profili sınırı (ADR-022): [TR] işaretli ülkeye özgü kod yalnızca profil projesinde olabilir (mimari testle korunacak, C3).

## C# stili
- `Nullable` açık, `TreatWarningsAsErrors` açık, `AnalysisLevel` = `latest-recommended`. Uyarıyı `#pragma` ile susturma; gerekiyorsa gerekçeli `[SuppressMessage]`.
- File-scoped namespace. Namespace = klasör yolu.
- Sınıflar varsayılan olarak `sealed` ve `internal`.
- DTO, event, komut ve değer nesneleri için `record` (eventler için `sealed record`, sadece `init`).
- Aggregate ID'leri strongly-typed: `readonly record struct VehicleId(Guid Value)`. Yeni ID'ler `Guid.CreateVersion7()`.
- Zaman: `DateTime.Now/UtcNow` **yasak**; `TimeProvider` enjekte et, tip olarak `DateTimeOffset` (UTC) kullan. Testlerde `FakeTimeProvider`.
- Para: `Money(long Minor, string Currency)`. `double`/`float` ile para hesabı yasak.
- Koordinat: domain'de `GeoPoint(double Lat, double Lon)`; NetTopologySuite tipleri sadece Infrastructure'da. Unutma: NTS'de `X = Lon`, `Y = Lat`, SRID 4326. Depolama (ADR-023): bölge `geometry(MultiPolygon, 4326)`, araç konumu `geography(Point, 4326)`; metre isteyen sorgular `geography` ifadesi üzerinden, her ikisi indeksli.
- Her async metot `CancellationToken` alır ve aşağı iletir. `async void` yasak, `.Result`/`.Wait()` yasak.
- `var` tip açıkça görünüyorsa kullanılır.
- Primary constructor sadece DI için; alan doğrulaması gerekiyorsa normal constructor.
- `#region` yok. Yorumlar "ne"yi değil "neden"i anlatır.
- Magic number yok: eşikler (`UnlockTimeout`, `GpsMaxAccuracyM`, `DeadbandM`...) `Options` sınıflarında, `appsettings.json`'dan gelir ve `ValidateOnStart` ile doğrulanır.

## Domain ve hata yönetimi
- İş kuralı ihlalleri exception değil `Result`/`Result<T>` ile döner (`Error` kodlu: `rentals.vehicle_already_rented`).
- Exception yalnızca gerçekten beklenmeyen durumlar için.
- Durum makineleri (MDS, kiralama) aggregate içinde; geçersiz geçiş `Result.Failure` döner. Durum alanına dışarıdan `set` yok.
- Aggregate'ler domain event biriktirir; outbox'a çeviri `SaveChanges` interceptor'ında olur.

## HTTP API
- Minimal API, feature başına bir endpoint sınıfı (`Features/<FeatureName>/`). MediatR yok; endpoint → handler sınıfı doğrudan.
- Hatalar RFC 9457 `ProblemDetails`; `type` alanında hata kodu. İş kuralı → 409/422, doğrulama → 400, yok → 404.
- Durum değiştiren `POST`'larda `Idempotency-Key` başlığı (en az `POST /rentals` için zorunlu). Uzun işlemler `202 Accepted` + `Location` döner, istemci durumu sorgular (ADR-014). Yetkilendirme: Keycloak JWT + rol → politika (ADR-009); A5'e kadar mevcut JWT kodu çalışır.
- Rotalar çoğul ve küçük harf: `/rentals/{id}/end`. JSON `camelCase`, enum'lar `snake_case` string (MDS/GBFS ile uyumlu).
- Her endpoint OpenAPI'de özet, olası yanıt kodları ve örnekle belgelenir.

## EF Core / PostgreSQL
- Modül başına `DbContext`, `HasDefaultSchema("<module>")`, migration geçmişi o şemada.
- İsimlendirme `EFCore.NamingConventions` ile `snake_case`.
- Konfigürasyon `IEntityTypeConfiguration<T>` sınıflarında; attribute ile eşleme yok.
- Okuma sorgularında `AsNoTracking()`. Lazy loading yok.
- Concurrency gerekiyorsa PostgreSQL `xmin` (`IsRowVersion()`).
- Unique/exclusion gibi kritik kısıtlar migration'da açıkça yazılır ve bir testle doğrulanır.
- Ham SQL gerekiyorsa (`FOR UPDATE SKIP LOCKED`, PostGIS fonksiyonları) parametreli `FromSql`/`SqlQuery` kullan; string birleştirme yasak.
- Migration'lar elle düzenlenebilir ama her zaman ileri yönlüdür; uygulanmış migration değiştirilmez.

## Mesajlaşma (RabbitMQ / MassTransit)
- MassTransit **8.x**'te kal (v9 ticari lisanslı). Sürümü `Directory.Packages.props`'ta sabitle. Taşıma kütüphanesi kararı açık (ADR-005, R-08); A3'ün başında verilir, o zamana kadar bu kural geçerli.
- Integration event isimleri geçmiş zaman (`TripStarted`), `.Contracts` içinde, `IIntegrationEvent` uygular, `EventId`/`OccurredAt`/`Version` taşır.
- Event şeması geriye uyumsuz değişmez: alan eklenebilir; kaldırma/yeniden adlandırma için yeni sürüm (`TripEndedV2`).
- Tüketici sınıfı adı `<Event>Consumer`, modülün `IntegrationEventHandlers/` klasöründe.

## MQTT / Telemetri
- Topic'ler ve payload'lar: hedef kaynak `OESC/design/device-protocol.md` (ADR-017, D2'de yazılır). O zamana kadar ARCHITECTURE.md §11 bugünkü protokolü anlatır; değişiklik önce ADR ile `OESC/design/04`'te, sonra §11'de. Komutların doğruluk kaynağı geçidin komut tablosudur, broker kuyruğu değil (ADR-004).
- Payload DTO'ları `Telemetry.Contracts` içinde, `v` alanı zorunlu. Her gelen mesaj doğrulanır; geçersiz mesaj loglanır + metrik, hattı durdurmaz.
- Cihaz mesajlarının sırası **her zaman** `(epoch, seq)` ile belirlenir, cihaz saatiyle değil.
- Alım hattında hiçbir adım tek bir mesaj yüzünden exception fırlatıp aboneliği düşürmez.
- MQTTnet 5'te managed client yok; yeniden bağlanma mantığı `Mqtt/` klasöründe tek yerde.

## Gözlemlenebilirlik
- Her modül/servis bir `ActivitySource` ve bir `Meter` tanımlar: isim `EScooterSharing.<Module>`.
- Metrik adları `<module>.<nesne>.<ölçüm>` (`rentals.unlock_ack_latency`), birimler UCUM (`ms`, `{message}`).
- Loglama yapılandırılmış: `logger.LogInformation("Rental {RentalId} started", id)`. Şablonda string interpolation yasak. Sıcak yollar için `[LoggerMessage]` source generator.
- PII loglanmaz: e-posta maskelenir, şifre/token asla.

## Test
- xUnit; assertion için **Shouldly** (FluentAssertions v8 ticari lisanslı).
- Test adı: `Metot_Durum_BeklenenSonuç` (`Start_WhenVehicleAlreadyRented_ReturnsConflict`). Gövde Arrange / Act / Assert.
- Veritabanı, Redis, RabbitMQ, Mosquitto ve Keycloak **mock'lanmaz** (sahte kimlik sağlayıcı yazılmaz, ADR-009/020): entegrasyon testleri Testcontainers ile gerçek konteyner kullanır. Konteynerler koleksiyon başına bir kez, testler arası temizlik Respawn ile.
- Mock sadece sistem sınırında (ödeme sağlayıcısı, e-posta gönderici) ve tercihen elle yazılmış fake ile.
- Zaman bağımlı testler `FakeTimeProvider` ile; `Task.Delay` ile bekleyen test yazma. Asenkron sonuç beklerken zaman aşımlı polling yardımcısı kullan.
- ADR-020'deki "zor problem" testleri (çift tahsis yarışı, tekrar/sırasız telemetri, bağlantı kopması, geç onay, eski konumla bitiş) silinmez, atlanmaz (`Skip`), zayıflatılmaz.
- Testler kategorize edilir: `[Trait("Category", "Unit" | "Integration" | "EndToEnd")]`.

## Paketler ve lisans
- Sürümler sadece `Directory.Packages.props`'ta (Central Package Management).
- Kullanılmayacaklar: MediatR, AutoMapper, FluentAssertions ≥ 8, MassTransit ≥ 9 (ticari lisans). Lisans politikası iki katmanlıdır (ADR-021): koda bağlanan NuGet paketleri MIT/Apache/BSD uyumlu olmalı; ayrı süreç olarak çalışan sunucu ve araçlar (PostGIS, RabbitMQ, Keycloak, k6, Terraform) açık kaynak ya da kaynağı açık olmalı, repo bunları dağıtmaz. Repo MIT.

## Git
- Conventional Commits: `feat(rentals): add unlock timeout sweeper`, `fix(telemetry): ...`, `test`, `docs`, `chore`, `refactor`. Scope = modül adı.
- Branch: `feat/<adım-no>-<kısa-ad>` (ör. `feat/8-position-version`), `dev`'den açılır; PR'lar `dev`'e. `prod` sadece `dev`'den sürüm birleşmesi alır (OESC/history/ARCHITECTURE.md K31).
- Bir PR = yol haritasında bir adım. PR açıklamasında: ne yapıldı, nasıl test edildi, `OESC/design/`'da (ADR) değişen bir şey var mı.
- Kod, yorumlar, commit mesajları ve README İngilizce; `OESC/design/`, ARCHITECTURE.md ve CLAUDE.md Türkçe.
- Sır (şifre, token, sertifika) commit edilmez; geliştirme değerleri `.env.example`'da, gerçek `.env` `.gitignore`'da.
