using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <remarks>
/// Kayıt (1.2), durum makinesi (1.3) ve konum (1.4) sütunları. ARCHITECTURE.md §10'daki <c>current_rental_id</c>
/// Rentals ile gelir (4.2).
/// </remarks>
internal sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public const string CodeIndexName = "ux_vehicles_code";

    public void Configure(EntityTypeBuilder<Vehicle> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Domain başka değerleri zaten reddeder; veritabanı son savunma hattıdır.
        builder.ToTable("vehicles", t => t.HasCheckConstraint("ck_vehicles_battery_pct", "battery_pct BETWEEN 0 AND 100"));
        builder.HasKey(v => v.Id);

        builder.Property(v => v.Code).HasMaxLength(Vehicle.MaxCodeLength).IsRequired();
        builder.HasIndex(v => v.Code).IsUnique().HasDatabaseName(CodeIndexName);

        // İki tablo da modülün kendi şemasında, bu yüzden gerçek bir foreign key serbest (CLAUDE.md yalnızca
        // şemalar arasında yasaklar).
        builder.HasOne<VehicleType>().WithMany().HasForeignKey(v => v.VehicleTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(v => v.State)
            .HasColumnName("vehicle_state")
            .HasConversion<SnakeCaseEnumConverter<VehicleState>>()
            .IsRequired();

        builder.Property(v => v.ServiceStatus).HasConversion<SnakeCaseEnumConverter<ServiceStatus>>().IsRequired();
        builder.Property(v => v.LastEventType).HasConversion<SnakeCaseEnumConverter<VehicleEventType>>();
        builder.Property(v => v.StateBeforeCommsLost).HasConversion<SnakeCaseEnumConverter<VehicleState>>();
        builder.Property(v => v.IsContactable);
        builder.Property(v => v.LastSeenAt);

        builder.Property(v => v.LastLocation)
            .HasConversion<GeoPointToPointConverter>()
            .HasColumnType(GeoPointToPointConverter.ColumnType);
        builder.Property(v => v.BatteryPct);
        builder.Property(v => v.IsLocked);
        builder.Property(v => v.LastAccuracyM);
        builder.Property(v => v.LastEpoch);
        builder.Property(v => v.LastSeq);

        // Geçmiş aggregate'in parçasıdır; geçiş ve geçmiş satırı birlikte kaydedilir, ama asla
        // yüklenmez: araç ona yalnızca ekleme yapar. Aynı şemadaki foreign key yetim satırı imkânsız kılar.
        builder.HasMany(v => v.StateHistory)
            .WithOne()
            .HasForeignKey(t => t.VehicleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(v => v.StateHistory).UsePropertyAccessMode(PropertyAccessMode.Field);

        // xmin: PostgreSQL'in gizli satır sürümü. Durum makinesi (1.3) araçları birkaç tüketiciden günceller;
        // bu, kayıp güncellemeyi imkânsız yapar: EF her UPDATE'e "WHERE xmin = <okuduğum değer>" ekler.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(v => v.DomainEvents);
    }
}
