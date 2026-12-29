using Microsoft.EntityFrameworkCore;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

internal sealed class FleetDbContext(DbContextOptions<FleetDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "fleet";

    public DbSet<VehicleType> VehicleTypes => Set<VehicleType>();

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    public DbSet<VehicleAllocation> VehicleAllocations => Set<VehicleAllocation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // PostGIS, PostgreSQL'e geometri tipleri ve mekânsal fonksiyonlar ekler. Migration
        // "CREATE EXTENSION IF NOT EXISTS postgis" çalıştırır; böylece sıfır bir veritabanı (ör. test konteyneri) da alır.
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.ApplyConfiguration(new VehicleTypeConfiguration());
        modelBuilder.ApplyConfiguration(new VehicleConfiguration());
        modelBuilder.ApplyConfiguration(new VehicleStateTransitionConfiguration());
        modelBuilder.ApplyConfiguration(new VehicleAllocationConfiguration());
    }
}
