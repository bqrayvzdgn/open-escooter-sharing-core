using MassTransit;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.FlowViewer.Sources;

/// <summary>Subscribes an <see cref="EventTap{TEvent}"/> to every integration event the contracts declare.</summary>
internal static class EventTaps
{
    /// <summary>One event per contracts assembly; the rest of each assembly is found by scanning.</summary>
    public static readonly Type[] EventTypes =
    [
        .. new[] { typeof(UserRegistered), typeof(VehicleRegistered), typeof(TripStarted), typeof(PaymentAuthorized), typeof(DeviceCommandRequested) }
            .SelectMany(marker => marker.Assembly.GetExportedTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IIntegrationEvent))),
    ];

    public static IServiceCollection AddEventTaps(this IServiceCollection services, string rabbitMq)
    {
        var taps = EventTypes.Select(t => typeof(EventTap<>).MakeGenericType(t)).ToArray();
        return services.AddMassTransit(bus =>
        {
            foreach (var tap in taps)
            {
                bus.AddConsumer(tap);
            }

            bus.UsingRabbitMq((context, rabbit) =>
            {
                rabbit.Host(new Uri(rabbitMq));
                // Same publish topology as the other hosts, so declaring the exchanges never disagrees with theirs.
                rabbit.Publish<IIntegrationEvent>(p => p.Exclude = true);
                rabbit.Publish<IntegrationEvent>(p => p.Exclude = true);

                // A queue of this process alone that disappears with it: nothing piles up while the tool is off.
                rabbit.ReceiveEndpoint($"flow-viewer-{Guid.CreateVersion7():N}", endpoint =>
                {
                    endpoint.AutoDelete = true;
                    endpoint.Durable = false;
                    foreach (var tap in taps)
                    {
                        endpoint.ConfigureConsumer(context, tap);
                    }
                });
            });
        });
    }
}
