using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Domain;

namespace EScooterSharing.Modules.Billing.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class PricingPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WhenValid_KeepsTheAmountsInMinorUnits()
    {
        // Act
        var plan = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), 2000, Now, null).Value;

        // Assert
        plan.UnlockFee.ShouldBe(Try(1000));
        plan.PerMinute.ShouldBe(Try(350));
        plan.PreAuthorization.ShouldBe(Try(10_000));
    }

    [Theory]
    [InlineData(-1, 350, 10_000)]
    [InlineData(1000, -1, 10_000)]
    [InlineData(1000, 350, 0)]
    public void Create_WhenAnAmountIsOutOfRange_Fails(long unlock, long perMinute, long preAuth)
    {
        // Act
        var result = PricingPlan.Create(null, Try(unlock), Try(perMinute), Try(preAuth), 2000, Now, null);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void Create_WhenCurrenciesDiffer_Fails()
    {
        // Act
        var result = PricingPlan.Create(null, Try(1000), new Money(350, "EUR"), Try(10_000), 2000, Now, null);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void Create_WhenItEndsBeforeItStarts_Fails()
    {
        // Act
        var result = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), 2000, Now, Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPricingPlan);
    }

    [Fact]
    public void IsActiveAt_IncludesStartAndExcludesEnd()
    {
        // Arrange
        var plan = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), 2000, Now, Now.AddDays(1)).Value;

        // Act / Assert
        plan.IsActiveAt(Now.AddTicks(-1)).ShouldBeFalse();
        plan.IsActiveAt(Now).ShouldBeTrue();
        plan.IsActiveAt(Now.AddDays(1)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 1350, 225)]
    [InlineData(60, 1350, 225)]
    [InlineData(61, 1700, 283)]
    [InlineData(600, 4500, 750)]
    public void Price_ChargesEveryStartedMinuteAndFindsTheTaxInside(int seconds, long total, long tax)
    {
        var plan = PricingPlan.Create(null, Try(1000), Try(350), Try(10_000), 2000, Now, null).Value;

        var charge = plan.Price(Now, Now.AddSeconds(seconds));

        charge.Total.ShouldBe(Try(total));
        charge.Tax.ShouldBe(Try(tax));
    }

    [Fact]
    public void Price_WhenTheTaxEndsInHalfAUnit_RoundsUp()
    {
        // 3 minor units at 100 % tax hold 1.5 of tax.
        var plan = PricingPlan.Create(null, Try(2), Try(1), Try(10_000), PricingPlan.MaxTaxRateBps, Now, null).Value;

        plan.Price(Now, Now).Tax.ShouldBe(Try(2));
    }

    private static Money Try(long minor) => new(minor, "TRY");
}
