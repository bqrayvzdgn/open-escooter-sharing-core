using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Fleet.Contracts;

namespace EScooterSharing.Modules.Fleet.Domain;

/// <summary>
/// <c>vehicle_state_history</c> tablosunun bir satırı: her MDS geçişinin yalnızca ekleme yapılan denetim kaydı;
/// MDS <c>/events</c> akışı bu veriden kurulur. Yalnızca <see cref="Vehicle"/> oluşturur; asla güncellenmez.
/// </summary>
internal sealed class VehicleStateTransition : Entity<Guid>
{
    /// <summary>Aynı zamanda veritabanı sütununun genişliği.</summary>
    public const int MaxSourceLength = 64;

    public VehicleStateTransition(
        VehicleId vehicleId,
        VehicleState fromState,
        VehicleState toState,
        VehicleEventType eventType,
        DateTimeOffset occurredAt,
        string source,
        Guid? correlationId)
        : base(Guid.CreateVersion7())
    {
        VehicleId = vehicleId;
        FromState = fromState;
        ToState = toState;
        EventType = eventType;
        OccurredAt = occurredAt;
        Source = source;
        CorrelationId = correlationId;
    }

    public VehicleId VehicleId { get; private set; }

    public VehicleState FromState { get; private set; }

    public VehicleState ToState { get; private set; }

    public VehicleEventType EventType { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Değişikliği kimin istediği, ör. <c>rentals</c> ya da <c>telemetry</c>.</summary>
    public string Source { get; private set; }

    /// <summary>Değişikliği sebebine bağlayan ID, ör. kiralama ya da integration event.</summary>
    public Guid? CorrelationId { get; private set; }
}
