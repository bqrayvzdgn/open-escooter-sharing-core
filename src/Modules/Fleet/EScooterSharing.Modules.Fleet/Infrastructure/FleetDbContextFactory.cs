using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>
/// Yalnızca <c>dotnet ef migrations add</c> kullanır; context'i tüm uygulamayı başlatmadan kurmanın bir yoluna
/// ihtiyacı var. Bağlantı cümlesi asla açılmaz: migration üretmek yalnızca modeli okur.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the EF Core design-time tooling through IDesignTimeDbContextFactory.")]
internal sealed class FleetDbContextFactory : IDesignTimeDbContextFactory<FleetDbContext>
{
    public FleetDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FleetDbContext>()
            .UseNpgsql("Host=localhost;Database=escootersharing;Username=escootersharing", npgsql => npgsql.UseNetTopologySuite())
            .Options;
        return new FleetDbContext(options);
    }
}
