using EScooterSharing.BuildingBlocks.Contracts;

namespace EScooterSharing.Modules.Fleet.Contracts;

/// <summary>
/// Bir araç MDS durumları arasında geçiş yaptı. Durumlar ve event tipi, MDS'in snake_case string'leridir
/// (<c>available</c>, <c>on_trip</c>, <c>trip_start</c>); tüketiciler bunları okumak için Fleet tiplerine ihtiyaç duymaz.
/// Rentals uygunluk okuma modelini bundan kurar. Şema yalnızca büyür (bir değişiklik V2 gerektirir).
/// </summary>
public sealed record VehicleStateChanged : IntegrationEvent
{
    public required Guid VehicleId { get; init; }

    public required string From { get; init; }

    public required string To { get; init; }

    /// <summary>Değişikliğe yol açan MDS <c>event_type</c> değeri.</summary>
    public required string EventType { get; init; }

    /// <summary>Değişikliğin olduğu an; bugün <see cref="IntegrationEvent.OccurredAt"/> ile aynı.</summary>
    public required DateTimeOffset At { get; init; }
}
