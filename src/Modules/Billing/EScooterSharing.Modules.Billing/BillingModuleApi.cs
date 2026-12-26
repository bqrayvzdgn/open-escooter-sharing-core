using Microsoft.EntityFrameworkCore;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing;

internal sealed class BillingModuleApi(BillingDbContext db, TimeProvider timeProvider) : IBillingModuleApi
{
    public async Task<PriceQuote?> GetQuoteAsync(VehicleTypeId type, CancellationToken cancellationToken)
    {
        var plan = await PricingPlans.FindActiveAsync(db, type.Value, timeProvider.GetUtcNow(), cancellationToken);
        return plan is null ? null : new PriceQuote(plan.Id.Value, plan.UnlockFee, plan.PerMinute, plan.PreAuthorization);
    }

    public Task<bool> HasValidPaymentMethodAsync(UserId userId, CancellationToken cancellationToken) =>
        db.PaymentMethods.AsNoTracking().AnyAsync(m => m.UserId == userId && m.IsDefault, cancellationToken);

    public Task<bool> HasOpenDebtAsync(UserId userId, CancellationToken cancellationToken) =>
        db.Payments.AsNoTracking().AnyAsync(p => p.UserId == userId && p.DebtMinor > 0, cancellationToken);
}

internal static class PricingPlans
{
    /// <summary>
    /// The vehicle type's own plan if one is active, otherwise the default plan (K28). If several are active, the one
    /// that started last wins: a new price takes over without closing the old plan first.
    /// </summary>
    public static async Task<PricingPlan?> FindActiveAsync(BillingDbContext db, Guid vehicleTypeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = await db.PricingPlans.AsNoTracking()
            .Where(p => (p.VehicleTypeId == vehicleTypeId || p.VehicleTypeId == null)
                && p.ValidFrom <= now
                && (p.ValidTo == null || p.ValidTo > now))
            .ToListAsync(cancellationToken);

        return candidates
            .OrderBy(p => p.VehicleTypeId is null)
            .ThenByDescending(p => p.ValidFrom)
            .FirstOrDefault();
    }
}
