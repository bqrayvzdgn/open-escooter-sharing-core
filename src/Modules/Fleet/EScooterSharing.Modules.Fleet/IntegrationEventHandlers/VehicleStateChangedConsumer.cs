using Microsoft.Extensions.Logging;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Fleet.Infrastructure;
using EScooterSharing.Modules.Fleet.Infrastructure.Geo;

namespace EScooterSharing.Modules.Fleet.IntegrationEventHandlers;

/// <summary>
/// Kuyruk: <c>fleet.vehicle-state-changed</c>. Fleet, Redis haritasını güncel tutmak için kendi event'ini tüketir:
/// <c>available</c> olan araç haritada görünür, başka her durum onu haritadan çıkarır.
/// </summary>
/// <remarks>
/// Neden <c>SaveChanges</c>'ten hemen sonra Redis'e yazmak yerine event? Outbox, durum değişikliği commit edildikten
/// sonra event'in yayınlanacağını garanti eder, süreç bir an sonra ölse bile; doğrudan yazma kaybolabilir ya da
/// sonradan geri alınan bir değişiklik için çalışabilirdi. Bu mesaj iki kez gelirse Inbox ikinci kopyayı atlar;
/// Inbox olmasa bile projeksiyon güncel satırı okuduğu için sonuç aynı olurdu.
/// </remarks>
internal sealed class VehicleStateChangedConsumer(
    FleetDbContext dbContext,
    VehicleGeoProjection projection,
    TimeProvider timeProvider,
    ILogger<VehicleStateChangedConsumer> logger)
    : IdempotentConsumer<VehicleStateChanged, FleetDbContext>(dbContext, timeProvider, logger)
{
    protected override Task HandleAsync(VehicleStateChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // Redis hatası exception fırlatır, Inbox satırı geri alınır ve MassTransit mesajı tekrar dener.
        return projection.ProjectAsync(new VehicleId(message.VehicleId), cancellationToken);
    }
}
