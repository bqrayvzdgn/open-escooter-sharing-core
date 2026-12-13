using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Rentals.Domain;

namespace ScooterShare.Modules.Rentals.Infrastructure;

internal sealed class RentalsDbContext(DbContextOptions<RentalsDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "rentals";

    public DbSet<Rental> Rentals => Set<Rental>();

    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new RentalConfiguration());
        modelBuilder.ApplyConfiguration(new IdempotencyKeyConfiguration());
    }
}
