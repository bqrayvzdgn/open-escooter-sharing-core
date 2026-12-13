using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Billing.Domain;

namespace EScooterSharing.Modules.Billing.Infrastructure;

internal sealed class PaymentAuthorizedMapper : DomainEventMapper<PaymentAuthorizedDomainEvent>
{
    protected override IIntegrationEvent Map(PaymentAuthorizedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new PaymentAuthorized
        {
            RentalId = domainEvent.RentalId,
            AuthorizationId = domainEvent.AuthorizationId,
            AmountMinor = domainEvent.Amount.Minor,
            Currency = domainEvent.Amount.Currency,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}

internal sealed class PaymentAuthorizationFailedMapper : DomainEventMapper<PaymentAuthorizationFailedDomainEvent>
{
    protected override IIntegrationEvent Map(PaymentAuthorizationFailedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return new PaymentAuthorizationFailed
        {
            RentalId = domainEvent.RentalId,
            Reason = domainEvent.Reason,
            OccurredAt = domainEvent.OccurredAt,
        };
    }
}
