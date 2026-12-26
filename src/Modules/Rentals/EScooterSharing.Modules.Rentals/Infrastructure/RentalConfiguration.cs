using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using EScooterSharing.BuildingBlocks.Infrastructure.Persistence;
using EScooterSharing.Modules.Rentals.Domain;

namespace EScooterSharing.Modules.Rentals.Infrastructure;

internal sealed class RentalConfiguration : IEntityTypeConfiguration<Rental>
{
    public const string OpenUserIndexName = "ux_rentals_open_user";
    public const string UnlockDeadlineIndexName = "ix_rentals_unlock_deadline";
    public const string EndDeadlineIndexName = "ix_rentals_end_deadline";

    /// <summary><c>status IN ('payment_pending', ...)</c>, generated from <see cref="RentalStatuses.Open"/> so SQL and code cannot drift.</summary>
    public static readonly string OpenStatusFilter =
        $"status IN ({string.Join(", ", RentalStatuses.Open.Order().Select(s => $"'{SnakeCase(s)}'"))})";

    public void Configure(EntityTypeBuilder<Rental> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("rentals");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Status).HasConversion<SnakeCaseEnumConverter<RentalStatus>>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.Mode).HasConversion<SnakeCaseEnumConverter<RentalMode>>().HasMaxLength(10).IsRequired();
        builder.Property(r => r.Currency).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(r => r.FailureReason).HasMaxLength(Rental.MaxFailureReasonLength);
        builder.Property(r => r.QuotedUnlockFeeMinor).HasColumnName("quoted_unlock_fee_minor");
        builder.Property(r => r.QuotedPerMinuteMinor).HasColumnName("quoted_per_minute_minor");

        // The race arbiter of §9.1 (K6): two INSERTs for the same vehicle (or the same user) while one is open —
        // PostgreSQL lets exactly one through and fails the other with 23505, whatever the code above did.
        builder.HasIndex(r => r.UserId).IsUnique().HasFilter(OpenStatusFilter).HasDatabaseName(OpenUserIndexName);

        // 4.3's sweeper looks only at rentals waiting for an unlock ack.
        builder.HasIndex(r => r.UnlockDeadline).HasFilter("status = 'unlock_pending'").HasDatabaseName(UnlockDeadlineIndexName);

        builder.HasIndex(r => r.EndDeadline).HasFilter("status = 'ending'").HasDatabaseName(EndDeadlineIndexName);
        builder.Property(r => r.LocationVerified);
        builder.Property(r => r.LockConfirmedAt);

        builder.OwnsMany(r => r.Commands, commands =>
        {
            commands.ToTable("rental_commands");
            commands.WithOwner().HasForeignKey("RentalId");
            commands.HasKey(c => c.CommandId);
            commands.Property(c => c.CommandId).ValueGeneratedNever();
            commands.Property(c => c.Type).HasMaxLength(RentalCommand.MaxTypeLength).IsRequired();
            commands.Property(c => c.Status).HasConversion<SnakeCaseEnumConverter<RentalCommandStatus>>().HasMaxLength(10).IsRequired();
        });
        builder.Navigation(r => r.Commands).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(r => r.Events, events =>
        {
            events.ToTable("rental_events");
            events.WithOwner().HasForeignKey("RentalId");
            events.HasKey(e => e.Id);
            events.Property(e => e.Id).ValueGeneratedNever();
            events.Property(e => e.Type).HasMaxLength(RentalEvent.MaxTypeLength).IsRequired();
            events.Property(e => e.Payload).HasColumnType("jsonb").IsRequired();
        });
        builder.Navigation(r => r.Events).UsePropertyAccessMode(PropertyAccessMode.Field);

        // xmin: an ack, the timeout sweeper and the rider may touch the same rental at once (4.3).
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(r => r.IsOpen);
        builder.Ignore(r => r.DomainEvents);
    }

    private static string SnakeCase(RentalStatus status) => JsonNamingPolicy.SnakeCaseLower.ConvertName(status.ToString());
}

internal sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public const string PrimaryKeyName = "pk_idempotency_keys";

    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("idempotency_keys");
        builder.HasKey(k => new { k.UserId, k.Key }).HasName(PrimaryKeyName);
        builder.Property(k => k.Key).HasMaxLength(IdempotencyKey.MaxKeyLength);
        builder.Property(k => k.RequestHash).HasMaxLength(IdempotencyKey.HashLength).IsFixedLength().IsRequired();
        builder.Property(k => k.ResponseBody).HasColumnType("jsonb").IsRequired();
    }
}
