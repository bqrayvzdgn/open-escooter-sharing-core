using System.Globalization;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using StackExchange.Redis;

namespace EScooterSharing.Modules.Fleet.Infrastructure.Geo;

/// <summary>
/// "Müsait araçlar nerede?" sorusunun Redis kopyası (ARCHITECTURE.md §12). Türetilmiş veridir: doğruluk kaynağı
/// PostgreSQL'dir ve <see cref="RebuildAsync"/> her anahtarı ondan yeniden oluşturabilir.
/// </summary>
/// <remarks>
/// Tek paragrafta Redis GEO: GEO set, skoru üyenin konumu olan (52 bit geohash olarak kodlanmış) bir sorted
/// set'tir. <c>GEOADD key lon lat member</c> bir nokta saklar (dikkat: NTS gibi önce boylam),
/// <c>GEOSEARCH key FROMLONLAT lon lat BYRADIUS 500 m ASC COUNT 50</c> dairenin içindeki üyeleri, en yakın önce,
/// mesafeleriyle döndürür. Bir noktayı silmek düz bir sorted set <c>ZREM</c>'idir. Her araç tipi için ayrı bir set
/// tutulur; böylece "yalnızca scooter" araması diğer tipleri taramaz.
/// <list type="bullet">
/// <item><c>fleet:geo:available:{vehicleTypeId}</c> — müsait araçların GEO set'i.</item>
/// <item><c>fleet:vehicle:{vehicleId}</c> — listeleme alanlarını tutan hash (<c>code</c>, <c>battery_pct</c>).</item>
/// <item><c>fleet:geo:type_ids</c> — GEO set'i olan tip id'leri; tip verilmeyen arama hangi set'leri okuyacağını
/// buradan bilir.</item>
/// </list>
/// <para>StackExchange.Redis komutları <see cref="CancellationToken"/> almaz; <c>WaitAsync</c> çağıranın beklemeyi
/// bırakmasını sağlar, ama gönderilmiş bir komut yine de sunucuda çalışır.</para>
/// </remarks>
internal sealed class FleetGeoIndex(IConnectionMultiplexer redis)
{
    public const string TypeIdsKey = "fleet:geo:type_ids";

    private const string CodeField = "code";
    private const string BatteryField = "battery_pct";
    private const string RebuildSuffix = ":rebuild";

    public static string AvailableKey(VehicleTypeId typeId) => $"fleet:geo:available:{typeId.Value:D}";

    public static string VehicleKey(VehicleId vehicleId) => $"fleet:vehicle:{vehicleId.Value:D}";

    /// <summary>Müsait bir aracı haritaya koyar (ya da taşır). Idempotent: iki kez çalıştırmak bir şey değiştirmez.</summary>
    public async Task AddAsync(VehicleGeoEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // MULTI/EXEC: üç yazma birlikte uygulanır, böylece bir arama noktayı hash'i olmadan asla görmez.
        var transaction = redis.GetDatabase().CreateTransaction();
        var writes = new List<Task>
        {
            transaction.GeoAddAsync(AvailableKey(entry.VehicleTypeId), ToGeoEntry(entry)),
            transaction.HashSetAsync(VehicleKey(entry.VehicleId), ToHashEntries(entry)),
            transaction.SetAddAsync(TypeIdsKey, TypeMember(entry.VehicleTypeId)),
        };
        await transaction.ExecuteAsync().WaitAsync(cancellationToken);
        await Task.WhenAll(writes).WaitAsync(cancellationToken);
    }

    /// <summary>Bir aracı haritadan çıkarır. Idempotent: orada olmayan bir aracı silmek hiçbir şey yapmaz.</summary>
    public async Task RemoveAsync(VehicleId vehicleId, VehicleTypeId typeId, CancellationToken cancellationToken)
    {
        var transaction = redis.GetDatabase().CreateTransaction();
        var writes = new List<Task>
        {
            transaction.SortedSetRemoveAsync(AvailableKey(typeId), Member(vehicleId)),
            transaction.KeyDeleteAsync(VehicleKey(vehicleId)),
        };
        await transaction.ExecuteAsync().WaitAsync(cancellationToken);
        await Task.WhenAll(writes).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Tüm index'i <paramref name="availableVehicles"/> ile değiştirir. Her set geçici bir anahtar altında kurulur ve
    /// atomik olan <c>RENAME</c> ile yerine konur: arama ya eski set'i ya yeniyi görür, asla yarım ya da boş bir set
    /// görmez.
    /// </summary>
    public async Task RebuildAsync(IReadOnlyCollection<VehicleGeoEntry> availableVehicles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(availableVehicles);
        var db = redis.GetDatabase();

        var byType = availableVehicles.GroupBy(v => v.VehicleTypeId).ToList();
        var previousTypes = (await db.SetMembersAsync(TypeIdsKey).WaitAsync(cancellationToken)).Select(m => m.ToString()).ToHashSet(StringComparer.Ordinal);

        foreach (var group in byType)
        {
            var key = AvailableKey(group.Key);
            await db.KeyDeleteAsync(key + RebuildSuffix).WaitAsync(cancellationToken);
            await db.GeoAddAsync(key + RebuildSuffix, group.Select(ToGeoEntry).ToArray()).WaitAsync(cancellationToken);
            await db.KeyRenameAsync(key + RebuildSuffix, key).WaitAsync(cancellationToken);

            var batch = db.CreateBatch();
            var writes = group.Select(v => batch.HashSetAsync(VehicleKey(v.VehicleId), ToHashEntries(v))).ToList();
            batch.Execute();
            await Task.WhenAll(writes).WaitAsync(cancellationToken);
        }

        // Artık hiç müsait aracı kalmayan bir tip, eski set'ini tutmamalı.
        var currentTypes = byType.Select(g => TypeMember(g.Key)).ToHashSet(StringComparer.Ordinal);
        foreach (var staleType in previousTypes.Except(currentTypes))
        {
            await db.KeyDeleteAsync($"fleet:geo:available:{staleType}").WaitAsync(cancellationToken);
        }

        if (currentTypes.Count == 0)
        {
            await db.KeyDeleteAsync(TypeIdsKey).WaitAsync(cancellationToken);
            return;
        }

        await db.KeyDeleteAsync(TypeIdsKey + RebuildSuffix).WaitAsync(cancellationToken);
        await db.SetAddAsync(TypeIdsKey + RebuildSuffix, currentTypes.Select(t => (RedisValue)t).ToArray()).WaitAsync(cancellationToken);
        await db.KeyRenameAsync(TypeIdsKey + RebuildSuffix, TypeIdsKey).WaitAsync(cancellationToken);
    }

    /// <summary><paramref name="radiusM"/> metre içindeki müsait araçlar, en yakın önce, en fazla <paramref name="maxResults"/> adet.</summary>
    public async Task<IReadOnlyList<NearbyVehicle>> SearchAsync(GeoPoint center, int radiusM, VehicleTypeId? typeId, int maxResults, CancellationToken cancellationToken)
    {
        var db = redis.GetDatabase();
        var typeIds = typeId is { } onlyType
            ? [onlyType]
            : (await db.SetMembersAsync(TypeIdsKey).WaitAsync(cancellationToken)).Select(m => new VehicleTypeId(Guid.Parse(m.ToString()))).ToList();

        var shape = new GeoSearchCircle(radiusM, GeoUnit.Meters);
        var searches = typeIds.Select(async type =>
        {
            var hits = await db.GeoSearchAsync(
                AvailableKey(type), center.Lon, center.Lat, shape, maxResults, demandClosest: true, Order.Ascending,
                GeoRadiusOptions.WithCoordinates | GeoRadiusOptions.WithDistance).WaitAsync(cancellationToken);
            return hits.Select(hit => (Type: type, Hit: hit));
        });

        // Her set zaten sıralı; birleştir ve genelde en yakın olanları tut.
        var closest = (await Task.WhenAll(searches).WaitAsync(cancellationToken))
            .SelectMany(hits => hits)
            .OrderBy(x => x.Hit.Distance)
            .Take(maxResults)
            .ToList();

        var details = await Task.WhenAll(closest.Select(x =>
            db.HashGetAsync(VehicleKey(ParseMember(x.Hit.Member)), [CodeField, BatteryField]))).WaitAsync(cancellationToken);

        var result = new List<NearbyVehicle>(closest.Count);
        for (var i = 0; i < closest.Count; i++)
        {
            var (type, hit) = closest[i];
            var code = details[i][0];
            if (code.IsNull || hit.Position is not { } position || hit.Distance is not { } distance)
            {
                // GEOSEARCH ile HMGET arasında silinmiş: artık müsait değil, dışarıda bırak.
                continue;
            }

            var battery = details[i][1];
            result.Add(new NearbyVehicle(
                ParseMember(hit.Member),
                type,
                code.ToString(),
                battery.IsNull ? null : (int)battery,
                new GeoPoint(position.Latitude, position.Longitude),
                distance));
        }

        return result;
    }

    private static GeoEntry ToGeoEntry(VehicleGeoEntry entry) => new(entry.Location.Lon, entry.Location.Lat, Member(entry.VehicleId));

    private static HashEntry[] ToHashEntries(VehicleGeoEntry entry) =>
        entry.BatteryPct is { } battery
            ? [new(CodeField, entry.Code), new(BatteryField, battery)]
            : [new(CodeField, entry.Code)];

    private static RedisValue Member(VehicleId vehicleId) => vehicleId.Value.ToString("D", CultureInfo.InvariantCulture);

    private static string TypeMember(VehicleTypeId typeId) => typeId.Value.ToString("D", CultureInfo.InvariantCulture);

    private static VehicleId ParseMember(RedisValue member) => new(Guid.Parse(member.ToString()));
}
