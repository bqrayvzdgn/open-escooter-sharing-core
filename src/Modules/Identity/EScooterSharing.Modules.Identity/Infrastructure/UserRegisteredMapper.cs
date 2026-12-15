using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Identity.Domain;

namespace EScooterSharing.Modules.Identity.Infrastructure;

/// <summary>Turns the module-internal domain event into the public <see cref="UserRegistered"/> event.</summary>
internal sealed class UserRegisteredMapper : DomainEventMapper<UserRegisteredDomainEvent>
{
    protected override IIntegrationEvent Map(UserRegisteredDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new UserRegistered
        {
            UserId = domainEvent.UserId.Value,
            Email = domainEvent.Email,
            DisplayName = domainEvent.DisplayName,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
