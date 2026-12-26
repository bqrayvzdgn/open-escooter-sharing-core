using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Domain;

namespace EScooterSharing.Modules.Billing.Domain;

/// <summary>What one ride costs; <paramref name="Tax"/> is included in <paramref name="Total"/>.</summary>
internal sealed record RideCharge(Money Total, Money Tax);

/// <summary>
/// The price of riding one vehicle type for a period (ARCHITECTURE.md §10). A plan never changes once riders may
/// have been quoted it: a new price is a new plan, and the old one gets a <see cref="ValidTo"/>.
/// </summary>
/// <remarks>
/// <see cref="VehicleTypeId"/> null makes it the default plan, used for any type without a plan of its own (K28):
/// vehicle type IDs differ per environment, so a seeded plan cannot name one.
/// </remarks>
internal sealed class PricingPlan : AggregateRoot<PricingPlanId>
{
    /// <summary>100 % in basis points (1/100 of a percent).</summary>
    public const int MaxTaxRateBps = 10_000;

    /// <summary>For EF Core, which cannot bind the <see cref="Money"/> parameters below.</summary>
    private PricingPlan()
        : base(default)
    {
        Currency = string.Empty;
    }

    private PricingPlan(PricingPlanId id, Guid? vehicleTypeId, Money unlockFee, Money perMinute, Money preAuthorization, int taxRateBps, DateTimeOffset validFrom, DateTimeOffset? validTo)
        : base(id)
    {
        VehicleTypeId = vehicleTypeId;
        Currency = unlockFee.Currency;
        UnlockFeeMinor = unlockFee.Minor;
        PerMinuteMinor = perMinute.Minor;
        PreAuthorizationMinor = preAuthorization.Minor;
        TaxRateBps = taxRateBps;
        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    public Guid? VehicleTypeId { get; private set; }

    public string Currency { get; private set; }

    public long UnlockFeeMinor { get; private set; }

    public long PerMinuteMinor { get; private set; }

    public long PreAuthorizationMinor { get; private set; }

    /// <summary>The tax already inside the prices, in basis points: 2000 = 20 %.</summary>
    public int TaxRateBps { get; private set; }

    public DateTimeOffset ValidFrom { get; private set; }

    public DateTimeOffset? ValidTo { get; private set; }

    public Money UnlockFee => new(UnlockFeeMinor, Currency);

    public Money PerMinute => new(PerMinuteMinor, Currency);

    public Money PreAuthorization => new(PreAuthorizationMinor, Currency);

    public static Result<PricingPlan> Create(
        Guid? vehicleTypeId, Money unlockFee, Money perMinute, Money preAuthorization, int taxRateBps, DateTimeOffset validFrom, DateTimeOffset? validTo)
    {
        var sameCurrency = unlockFee.Currency == perMinute.Currency && perMinute.Currency == preAuthorization.Currency;
        if (!sameCurrency || unlockFee.Minor < 0 || perMinute.Minor < 0 || preAuthorization.Minor <= 0 || validTo <= validFrom
            || taxRateBps is < 0 or > MaxTaxRateBps)
        {
            return BillingErrors.InvalidPricingPlan;
        }

        return new PricingPlan(PricingPlanId.New(), vehicleTypeId, unlockFee, perMinute, preAuthorization, taxRateBps, validFrom, validTo);
    }

    /// <summary>
    /// The price of a ride: the unlock fee plus every started minute, at least one. Prices include tax, so the tax is
    /// the part of the total that goes to the state, rounded half up.
    /// </summary>
    public RideCharge Price(DateTimeOffset startedAt, DateTimeOffset endedAt)
    {
        var duration = endedAt > startedAt ? endedAt - startedAt : TimeSpan.Zero;
        var minutes = Math.Max(1, (duration.Ticks + TimeSpan.TicksPerMinute - 1) / TimeSpan.TicksPerMinute);
        var total = checked(UnlockFeeMinor + (PerMinuteMinor * minutes));
        var divisor = MaxTaxRateBps + TaxRateBps;
        var tax = checked((total * TaxRateBps * 2) + divisor) / (divisor * 2);
        return new RideCharge(new Money(total, Currency), new Money(tax, Currency));
    }

    /// <summary>From <see cref="ValidFrom"/> (inclusive) to <see cref="ValidTo"/> (exclusive).</summary>
    public bool IsActiveAt(DateTimeOffset at) => at >= ValidFrom && (ValidTo is null || at < ValidTo);
}
