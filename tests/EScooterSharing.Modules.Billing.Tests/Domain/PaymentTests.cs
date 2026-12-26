using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Money PreAuth = new(10_000, "TRY");

    [Fact]
    public void Authorized_RaisesPaymentAuthorizedWithTheHeldAmount()
    {
        // Act
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);

        // Assert
        payment.Status.ShouldBe(PaymentStatus.Authorized);
        payment.IdempotencyKey.ShouldBe(Payment.AuthorizeKey(payment.RentalId));
        var raised = payment.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<PaymentAuthorizedDomainEvent>();
        raised.Amount.ShouldBe(PreAuth);
        raised.AuthorizationId.ShouldBe("auth_1");
    }

    [Fact]
    public void Failed_RaisesPaymentAuthorizationFailedWithTheReason()
    {
        // Act
        var payment = Payment.Failed(Guid.CreateVersion7(), UserId.New(), "declined", PreAuth, Now);

        // Assert
        payment.Status.ShouldBe(PaymentStatus.Failed);
        payment.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<PaymentAuthorizationFailedDomainEvent>().Reason.ShouldBe("declined");
    }

    [Fact]
    public void Release_WhenAuthorized_MarksReleased()
    {
        // Arrange
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);

        // Act
        var result = payment.Release(Now.AddMinutes(1));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        payment.Status.ShouldBe(PaymentStatus.Released);
        payment.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void Release_WhenAlreadyReleased_ReturnsInvalidTransition()
    {
        // Arrange
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);
        payment.Release(Now);

        // Act
        var result = payment.Release(Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPaymentTransition);
    }

    [Fact]
    public void Release_WhenFailed_ReturnsInvalidTransition()
    {
        // Arrange: a failed payment never held anything
        var payment = Payment.Failed(Guid.CreateVersion7(), UserId.New(), "declined", PreAuth, Now);

        // Act
        var result = payment.Release(Now);

        // Assert
        result.Error.ShouldBe(BillingErrors.InvalidPaymentTransition);
    }

    [Theory]
    [InlineData(4500, 4500, 0)]
    [InlineData(11_500, 10_000, 1500)]
    public void ConfirmCapture_TakesAtMostTheHeldAmountAndLeavesTheRestAsDebt(long price, long captured, long debt)
    {
        var payment = Priced(price);

        payment.ConfirmCapture(Now).IsSuccess.ShouldBeTrue();

        payment.Status.ShouldBe(PaymentStatus.Captured);
        payment.CapturedMinor.ShouldBe(captured);
        payment.DebtMinor.ShouldBe(debt);
    }

    [Fact]
    public void DeclineCapture_MakesTheWholePriceDebt()
    {
        var payment = Priced(4500);

        payment.DeclineCapture("card_declined", Now).IsSuccess.ShouldBeTrue();

        payment.Status.ShouldBe(PaymentStatus.CaptureFailed);
        payment.DebtMinor.ShouldBe(4500);
    }

    [Fact]
    public void PostponeCapture_DoublesTheWaitUpToTheMaximum()
    {
        var payment = Priced(4500);
        var waits = new List<double>();

        for (var i = 0; i < 4; i++)
        {
            payment.PostponeCapture(Now, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30));
            waits.Add((payment.NextCaptureAt!.Value - Now).TotalSeconds);
        }

        waits.ShouldBe([5, 10, 20, 30]);
    }

    [Fact]
    public void RequestCapture_WhenNothingIsHeld_IsRefused()
    {
        var payment = Priced(4500);
        payment.ConfirmCapture(Now);

        var result = payment.RequestCapture(new Money(1, "TRY"), Money.Zero("TRY"), Now);

        result.Error.ShouldBe(BillingErrors.InvalidPaymentTransition);
    }

    private static Payment Priced(long price)
    {
        var payment = Payment.Authorized(Guid.CreateVersion7(), UserId.New(), PreAuth, "auth_1", Now);
        payment.RequestCapture(new Money(price, "TRY"), Money.Zero("TRY"), Now).IsSuccess.ShouldBeTrue();
        return payment;
    }
}
