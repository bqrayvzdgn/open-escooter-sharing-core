using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing.Contracts;

/// <summary>Read-only questions other modules may ask Billing synchronously (ARCHITECTURE.md §7.2).</summary>
public interface IBillingModuleApi
{
    /// <summary>
    /// The price in force now for a vehicle type: its own plan if it has one, otherwise the default plan. Null when
    /// no plan applies, so the vehicle cannot be rented.
    /// </summary>
    Task<PriceQuote?> GetQuoteAsync(VehicleTypeId type, CancellationToken cancellationToken);

    /// <summary>Whether the user has a default card the pre-authorization can be placed on.</summary>
    Task<bool> HasValidPaymentMethodAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Whether a ride of the user is still not paid for; such a user may not rent (FR-PY-06).</summary>
    Task<bool> HasOpenDebtAsync(UserId userId, CancellationToken cancellationToken);
}
