# A2 — Redis'i kaldır (plan)

**Durum:** Onaylandı (S1–S3 önerileriyle), uygulandı; `dotnet build` uyarısız, `Category!=EndToEnd` testleri yeşil. (A1 planı git geçmişinde: PR #47.)
**Kaynak:** [05 §4 A2](../docs/design/05-reconciliation.md#faz-a--zemin-iş-modüllerinden-önce), [04 ADR-008](../docs/design/04-system-design.md), 05 §2 envanter satırları (Redis, Fleet GEO, Telemetry önbelleği)
**Bitti kriteri (05):** `NearbyVehiclesTests` yalnızca PostGIS ile yeşil; compose'da `redis` yok.
**Kapsam sınırı:** Yalnızca Redis ve ona bağlı kod. `VehicleStateChanged` olayı, konum tüketicisinin sürüm mantığı, tahsis vb. B adımlarına kalır.
**Dal:** `chore/remove-redis` (Conventional Branch; proje sahibinin isteği). PR `dev`'e açılır.

---

## 1. Bugün Redis ne yapıyor (uçtan uca)

**Fleet: yakındaki araçlar (okuma modeli)**
1. Araç durumu değişir → `Vehicle` domain event → Outbox → RabbitMQ → `VehicleStateChangedConsumer` → `VehicleGeoProjection.ProjectAsync` → satırı PostgreSQL'den yeniden okur → `FleetGeoIndex` Redis'e `GEOADD`+hash (müsaitse) ya da `ZREM`+`DEL`.
2. Telemetry'den `VehiclePositionChanged` gelir → `VehiclePositionChangedConsumer` satırı günceller, `SaveChanges`, sonra aynı projeksiyonu çalıştırır.
3. Açılışta `GeoIndexRebuildService` tüm haritayı PostgreSQL'den yeniden kurar.
4. `GET /vehicles/nearby` → `GetNearbyVehiclesHandler` önce `FleetGeoIndex.SearchAsync` (Redis `GEOSEARCH`); `RedisException` olursa `PostGisNearbyVehicles` (aynı soru, `ST_DWithin` + `ST_Distance`, kısmi GiST indeksi `ix_vehicles_available_location`) ve `fleet.nearby.fallbacks` metriği.

**Telemetry: son durum önbelleği**
5. `TelemetryBatchPersister` toplu yazım + outbox transaction'ını commit eder, **sonra** `VehicleStateCache.WriteAsync` Redis hash'e yazar (`telemetry:vehicle:{id}:state`). Hiçbir yerde okunmuyor; yalnızca testte okunuyor. Cihaz son durumunun doğruluk kaynağı zaten `devices.last_epoch/last_seq` ve geçmiş tablosu.

**Altyapı:** `BuildingBlocks.Infrastructure/Redis/RedisExtensions.cs`, iki host'ta `AddEScooterSharingRedis` + `AddRedis` sağlık kontrolü, compose `redis` servisi, `Directory.Packages.props` (3 paket), `TestInfrastructure` (Redis konteyneri), 6 test fixture'ında `ConnectionStrings:Redis`.

## 2. Yapılacaklar

### Kod (silinenler)
- `Fleet/Infrastructure/Geo/`: `FleetGeoIndex`, `GeoIndexRebuildService`, `VehicleGeoProjection`, `VehicleGeoEntry` (sadece `NearbyVehicle` kayıt tipi kalır, `PostGisNearbyVehicles` kullanıyor; `Geo/` içinde kalır). `FleetGeoOptions` kalır (`Fleet:Geo`, Redis'e özgü değil).
- `VehicleStateChangedConsumer` silinir (tek işi Redis'i beslemekti). Olayın kendisi, mapper'ı ve `Contracts/VehicleStateChanged.cs` **kalır**: B4'te "araç durumu değişti" olarak yeniden kullanılacak (05 §2). Bedel: mevcut ortamlarda RabbitMQ'da `fleet.vehicle-state-changed` kuyruğu artık tüketicisiz kalır; yeni kurulumlarda hiç oluşmaz.
- `VehiclePositionChangedConsumer`: projeksiyon çağrısı çıkar; `SaveChanges` kalır (yorum güncellenir). `VehicleReservedConsumer`, `FleetModuleApi`, `FleetModule` yorumlarındaki Redis atıfları temizlenir.
- `GetNearbyVehiclesHandler`: Redis yolu, `try/catch`, fallback metriği çıkar; doğrudan `PostGisNearbyVehicles`. `FleetTelemetry.NearbyFallbacks` silinir.
- `FleetModule`: `AddEScooterSharingRedis`, `FleetGeoIndex`, `VehicleGeoProjection`, `GeoIndexRebuildService` kayıtları çıkar.
- Telemetry: `VehicleStateCache` silinir; `TelemetryBatchPersister`'dan `stateCache` ve `latest` sözlüğü çıkar (`RecordTelemetry` dönüş değeri hâlâ throttle için kullanılıyor, mantık aynı); kayıttan `AddEScooterSharingRedis`, `AddRedis`, connection string kontrolü çıkar.
- `BuildingBlocks.Infrastructure/Redis/RedisExtensions.cs` silinir. `Api/Program.cs`'ten Redis connection string + `AddRedis` çıkar. `ApiDefaultsExtensions` yorumundaki "Redis" kelimesi.

### Paketler, altyapı, ayarlar
- `Directory.Packages.props`: `StackExchange.Redis`, `AspNetCore.HealthChecks.Redis`, `Testcontainers.Redis` ve ilgili yorum silinir; 4 csproj'tan referanslar çıkar. Yeni paket yok.
- `deploy/docker-compose.yml`: `redis` servisi, `api` ve `telemetry`'deki `ConnectionStrings__Redis` ve `depends_on.redis`.
- `appsettings.Development.json` (Api, Telemetry): `Redis` bağlantı dizesi.
- `tools/postman`: nearby ve health açıklamaları.
- Mimari test (`ArchitectureRules.cs:97`): `.Contracts` yasak listesindeki `"StackExchange.Redis"` kalır mı çıkar mı? Öneri: paket artık repoda yok, listeden çıkar.

### Testler
- `InfrastructureFixture`: Redis konteyneri, `RedisConnectionString` çıkar; 6 fixture'dan `UseSetting("ConnectionStrings:Redis", …)` çıkar (Fleet, Identity, Zones, Rentals, Billing, Telemetry).
- `NearbyVehiclesTests` (PostGIS-only):
  - Kalır, sadeleşir (artık eventual değil, anında tutarlı; `Eventually` polling gerekmez): `GetNearby_WhenVehiclesAround_…`, `GetNearby_WhenVehicleLeavesAvailable_…` (adı `…IsNotListed` olur), 400/400/401, `Seed_…`.
  - Silinir (Redis'e özgü, test ettikleri şey kalmadı): `VehicleStateChangedConsumer_…TwiceSame…`, `…IsStale…`, `Rebuild_WhenRedisWasFlushed…`, `…WhenRedisIsUnreachable_FallsBackToPostGis`. **ADR-020 "zor problem" listesinde bunlar yok** (tekrar/sırasız telemetri testleri Telemetry ve konum tüketicisi tarafında, onlara dokunmuyorum); yine de silinen test sayısını PR açıklamasında açıkça yazacağım.
  - Yeni: `GetNearby_WhenQueried_UsesTheGistIndex` — `ix_vehicles_available_location` kullanıldığını `EXPLAIN` ile doğrular (`ZoneImportTests`'taki yöntem; küçük tabloda planlayıcı seq scan seçebileceği için o testteki gibi `enable_seqscan` kapatılır). Bu, silinen fallback testinin `competency.md`'deki "PostGIS + GiST" kanıtının yerini alır.
- `VehiclePositionChangedConsumerTests`: Redis flush satırı ve using'i çıkar, testler aynı (konum + tekrar + eski konum).
- `TelemetryIngestionTests`: `Ingest_WhenScooterReports_StoresPointInTodaysPartitionAndRedisState` → `…InTodaysPartition`; Redis assertion'ı çıkar. Son durum doğrulaması zaten `devices.last_epoch/last_seq` testlerinde.

### Doküman (aynı PR)
- `docs/design/competency.md`: Test satırındaki "gerçek Redis konteyneri — A2'de kalkar" ve TelemetryIngestion "dört gerçek konteyner" ifadeleri, Veritabanı satırındaki fallback test adı güncellenir; Durum sütunu gerekiyorsa. (Kural: kanıtı sahte bırakmam.)
- `README.md:33` ("Redis GEO"), `CONTRIBUTING.md:26`, `CHANGELOG.md` (Unreleased: Removed Redis).
- `ARCHITECTURE.md`: §12 başına "değişti → ADR-008, A2'de uygulandı" notu zaten K20 satırında var; §12 gövdesine dokunmuyorum (tarihçe). `docs/learning-notes/M1.md` tarihçe, dokunmuyorum.
- ADR gerekmiyor: ADR-008 zaten kararı içeriyor, sapma yok.

## 3. Kontrol listesi
1. [ ] `grep -rni redis` yalnızca tarihçe dokümanlarında (ARCHITECTURE.md, learning-notes, CHANGELOG eski girişleri, 04/05 tasarım metni) kalır.
2. [ ] `dotnet build` uyarısız.
3. [ ] `dotnet test --filter "Category!=EndToEnd"` yeşil; Fleet, Telemetry, mimari testler özellikle.
4. [ ] `docker compose -f deploy/docker-compose.yml config` geçerli ve `redis` yok.
5. [ ] PR açıklaması: ne yapıldı, silinen testler ve neden, test nasıl yapıldı, ADR değişikliği yok; Yetkinlik satırı.

## 4. Açık sorular (onayını istiyorum)
- **S1. Tüketici silme:** `VehicleStateChangedConsumer` silinsin, olay ve mapper kalsın (önerim). Alternatif: olayı da şimdi sil; ama 05'e göre B4'te yeniden kullanılacak ve silip geri yazmak boşa iş.
- **S2. Test kapsamı:** Redis'e özgü 4 test silinsin, yerine GiST `EXPLAIN` testi eklensin (önerim).
- **S3. Doğrulama ortamı:** Bu oturumda `dotnet` kurulu değil, Docker var. CI'ı durdurdunuz. Önerim: önce `dotnet` SDK'yı kurmayı denemek (paket ağı izin veriyorsa) ve build/test'i burada koşmak; olmazsa PR'ı **taslak** açıp CI'ı yalnızca sizin onayınızla çalıştırmak.
