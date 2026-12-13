using Microsoft.Extensions.Time.Testing;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Telemetry.Contracts.Commands;

namespace EScooterSharing.Modules.Rentals.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class RentalTests
{
    private static readonly TimeSpan UnlockTimeout = TimeSpan.FromSeconds(15);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));

    private static readonly PriceQuote Quote = new(
        Guid.CreateVersion7(), new Money(1000, "TRY"), new Money(350, "TRY"), new Money(10000, "TRY"));

    [Fact]
    public void Request_CopiesThePriceAndRaisesRentalRequested()
    {
        // Arrange
        var userId = UserId.New();
        var vehicleId = new VehicleId(Guid.CreateVersion7());

        // Act
        var rental = Rental.Request(userId, vehicleId, Quote, _time.GetUtcNow());

        // Assert
        rental.Status.ShouldBe(RentalStatus.PaymentPending);
        rental.IsOpen.ShouldBeTrue();
        rental.QuotedUnlockFeeMinor.ShouldBe(1000);
        rental.QuotedPerMinuteMinor.ShouldBe(350);
        rental.Currency.ShouldBe("TRY");
        rental.PricingPlanId.ShouldBe(Quote.PricingPlanId);
        var requested = rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<RentalRequestedDomainEvent>();
        requested.UserId.ShouldBe(userId);
        requested.VehicleId.ShouldBe(vehicleId);
    }

    [Fact]
    public void ConfirmPayment_WhenPaymentPending_SendsOneUnlockAndReservesTheVehicleUntilTheDeadline()
    {
        // Arrange
        var rental = NewRental();
        rental.DequeueDomainEvents();
        var now = _time.GetUtcNow();

        // Act
        var result = rental.ConfirmPayment(now, UnlockTimeout);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.UnlockPending);
        rental.UnlockRequestedAt.ShouldBe(now);
        rental.UnlockDeadline.ShouldBe(now + UnlockTimeout);

        var command = rental.Commands.ShouldHaveSingleItem();
        command.Type.ShouldBe(DeviceCommandTypes.Unlock);
        command.Status.ShouldBe(RentalCommandStatus.Sent);

        rental.DomainEvents.Count.ShouldBe(2);
        var unlock = rental.DomainEvents.OfType<UnlockRequestedDomainEvent>().ShouldHaveSingleItem();
        unlock.CommandId.ShouldBe(command.CommandId);
        unlock.ExpiresAt.ShouldBe(now + UnlockTimeout);
        rental.DomainEvents.OfType<VehicleReservedDomainEvent>().ShouldHaveSingleItem().ExpiresAt.ShouldBe(now + UnlockTimeout);
    }

    [Fact]
    public void ConfirmPayment_WhenAlreadyConfirmed_IsRefusedAndSendsNothingNew()
    {
        // Arrange: the same answer from Billing under a new event id
        var rental = NewRental();
        rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);
        rental.DequeueDomainEvents();

        // Act
        var result = rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(RentalErrors.InvalidTransition);
        rental.Commands.Count.ShouldBe(1);
        rental.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void CancelPayment_WhenPaymentPending_ClosesTheRentalWithTheReason()
    {
        // Arrange
        var rental = NewRental();

        // Act
        var result = rental.CancelPayment(PaymentFailureReasons.Declined, _time.GetUtcNow());

        // Assert
        result.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.Cancelled);
        rental.IsOpen.ShouldBeFalse();
        rental.FailureReason.ShouldBe(PaymentFailureReasons.Declined);
        rental.EndedAt.ShouldBe(_time.GetUtcNow());
    }

    [Fact]
    public void ConfirmPayment_WhenCancelled_IsRefused()
    {
        // Arrange: a late "authorized" after a "failed" must not unlock the scooter
        var rental = NewRental();
        rental.CancelPayment(PaymentFailureReasons.Declined, _time.GetUtcNow());

        // Act
        var result = rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);

        // Assert
        result.IsFailure.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.Cancelled);
        rental.Commands.ShouldBeEmpty();
    }

    [Fact]
    public void CancelPayment_WhenUnlockPending_IsRefused()
    {
        // Arrange
        var rental = NewRental();
        rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);

        // Act
        var result = rental.CancelPayment(PaymentFailureReasons.Declined, _time.GetUtcNow());

        // Assert
        result.IsFailure.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.UnlockPending);
    }

    [Fact]
    public void OpenStatuses_AreExactlyTheOnesOfTheStateDiagram()
    {
        // Assert: ARCHITECTURE.md §8.1 "Açık durumlar"; the unique indexes are generated from this set
        RentalStatuses.Open.ShouldBe(
            [RentalStatus.PaymentPending, RentalStatus.Reserved, RentalStatus.UnlockPending, RentalStatus.Active, RentalStatus.Ending],
            ignoreOrder: true);
    }

    private Rental NewRental() => Rental.Request(UserId.New(), new VehicleId(Guid.CreateVersion7()), Quote, _time.GetUtcNow());
}
