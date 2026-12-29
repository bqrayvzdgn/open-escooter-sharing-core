using System.Text.Json;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Domain;

namespace EScooterSharing.Modules.Fleet.Infrastructure;

/// <summary>
/// Modül içi domain event'i public <see cref="VehicleStateChanged"/> event'ine çevirir. Enum'lar, veritabanının
/// sakladığı snake_case string'lere dönüşür (<see cref="BuildingBlocks.Infrastructure.Persistence.SnakeCaseEnumConverter{TEnum}"/>).
/// </summary>
internal sealed class VehicleStateChangedMapper : DomainEventMapper<VehicleStateChangedDomainEvent>
{
    protected override IIntegrationEvent Map(VehicleStateChangedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new VehicleStateChanged
        {
            VehicleId = domainEvent.VehicleId.Value,
            From = ToMdsName(domainEvent.From),
            To = ToMdsName(domainEvent.To),
            EventType = ToMdsName(domainEvent.EventType),
            At = domainEvent.OccurredAt,
            OccurredAt = domainEvent.OccurredAt,
        };
    }

    private static string ToMdsName<TEnum>(TEnum value)
        where TEnum : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
}
