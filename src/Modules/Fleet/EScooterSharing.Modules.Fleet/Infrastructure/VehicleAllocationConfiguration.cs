using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

internal sealed class VehicleAllocationConfiguration : IEntityTypeConfiguration<VehicleAllocation>
{
    public const string OpenAllocationIndexName = "ux_vehicle_allocations_open_vehicle";

    public void Configure(EntityTypeBuilder<VehicleAllocation> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("vehicle_allocations");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.OwnerKind).HasConversion<SnakeCaseEnumConverter<AllocationOwnerKind>>().IsRequired();
        builder.Property(a => a.OwnerId);
        builder.Property(a => a.Phase).HasConversion<SnakeCaseEnumConverter<AllocationPhase>>().IsRequired();
        builder.Property(a => a.AllocatedAt);
        builder.Property(a => a.ReleasedAt);

        builder.HasOne<Vehicle>().WithMany().HasForeignKey(a => a.VehicleId).OnDelete(DeleteBehavior.Restrict);

        // The invariant of ADR-006, held by the database: one open allocation per vehicle. Released rows are not in
        // the index, so they pile up as history without blocking the next rider.
        builder.HasIndex(a => a.VehicleId)
            .IsUnique()
            .HasFilter("released_at IS NULL")
            .HasDatabaseName(OpenAllocationIndexName);
    }
}
