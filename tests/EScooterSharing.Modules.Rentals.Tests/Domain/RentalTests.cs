using Microsoft.Extensions.Time.Testing;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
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
    public void ConfirmPayment_WhenPaymentPending_SendsOneUnlockThatExpiresAtTheDeadline()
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

        var unlock = rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<UnlockRequestedDomainEvent>();
        unlock.CommandId.ShouldBe(command.CommandId);
        unlock.ExpiresAt.ShouldBe(now + UnlockTimeout);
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

    [Fact]
    public void ConfirmUnlock_WhenUnlockPending_StartsTheTripAndRaisesTripStarted()
    {
        // Arrange
        var rental = PendingUnlock(out var unlockId);
        var location = new GeoPoint(41.0, 29.0);
        _time.Advance(TimeSpan.FromSeconds(3));
        var now = _time.GetUtcNow();

        // Act
        var result = rental.ConfirmUnlock(unlockId, location, now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.Active);
        rental.StartedAt.ShouldBe(now);
        rental.Commands.ShouldHaveSingleItem().Status.ShouldBe(RentalCommandStatus.Acked);
        var started = rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<TripStartedDomainEvent>();
        started.StartedAt.ShouldBe(now);
        started.StartLocation.ShouldBe(location);
        rental.Events[^1].Type.ShouldBe(RentalEventTypes.UnlockConfirmed);
    }

    [Fact]
    public void ConfirmUnlock_WhenTheCommandIsNotThisRentals_ReturnsUnknownCommand()
    {
        // Arrange
        var rental = PendingUnlock(out _);

        // Act
        var result = rental.ConfirmUnlock(Guid.CreateVersion7(), null, _time.GetUtcNow());

        // Assert
        result.Error.ShouldBe(RentalErrors.UnknownCommand);
        rental.Status.ShouldBe(RentalStatus.UnlockPending);
    }

    [Fact]
    public void ConfirmUnlock_WhenTheUnlockAlreadyFailed_IsRefusedAndStartsNothing()
    {
        // Arrange
        var rental = PendingUnlock(out var unlockId);
        rental.FailUnlock(RentalUnlockFailureReasons.Timeout, _time.GetUtcNow());
        rental.DequeueDomainEvents();

        // Act
        var result = rental.ConfirmUnlock(unlockId, null, _time.GetUtcNow());

        // Assert
        result.Error.ShouldBe(RentalErrors.InvalidTransition);
        rental.Status.ShouldBe(RentalStatus.UnlockFailed);
        rental.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void FailUnlock_WhenUnlockPending_ClosesTheRentalAndRaisesRentalUnlockFailed()
    {
        // Arrange
        var rental = PendingUnlock(out _);
        var now = _time.GetUtcNow();

        // Act
        var result = rental.FailUnlock(RentalUnlockFailureReasons.Timeout, now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.UnlockFailed);
        rental.IsOpen.ShouldBeFalse();
        rental.FailureReason.ShouldBe(RentalUnlockFailureReasons.Timeout);
        rental.EndedAt.ShouldBe(now);
        rental.Commands.ShouldHaveSingleItem().Status.ShouldBe(RentalCommandStatus.Expired);
        rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<RentalUnlockFailedDomainEvent>().Reason.ShouldBe(RentalUnlockFailureReasons.Timeout);
        rental.Events[^1].Type.ShouldBe(RentalEventTypes.UnlockFailed);
    }

    [Fact]
    public void FailUnlock_WhenCalledTwice_SecondIsRefusedAndRaisesNothing()
    {
        // Arrange: the sweeper and DeviceCommandExpired both fail the same rental
        var rental = PendingUnlock(out _);
        rental.FailUnlock(RentalUnlockFailureReasons.Timeout, _time.GetUtcNow());
        rental.DequeueDomainEvents();

        // Act
        var result = rental.FailUnlock(RentalUnlockFailureReasons.Timeout, _time.GetUtcNow());

        // Assert
        result.Error.ShouldBe(RentalErrors.InvalidTransition);
        rental.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void FailUnlock_WhenRejected_MarksTheUnlockRejected()
    {
        // Arrange
        var rental = PendingUnlock(out _);

        // Act
        rental.FailUnlock(RentalUnlockFailureReasons.Rejected, _time.GetUtcNow());

        // Assert
        rental.FailureReason.ShouldBe(RentalUnlockFailureReasons.Rejected);
        rental.Commands.ShouldHaveSingleItem().Status.ShouldBe(RentalCommandStatus.Rejected);
    }

    [Fact]
    public void CompensateLateUnlock_WhenCalledTwice_SendsExactlyOneLock()
    {
        // Arrange
        var rental = PendingUnlock(out var unlockId);
        rental.FailUnlock(RentalUnlockFailureReasons.Timeout, _time.GetUtcNow());
        rental.DequeueDomainEvents();
        var now = _time.GetUtcNow();

        // Act
        var first = rental.CompensateLateUnlock(unlockId, now, TimeSpan.FromSeconds(30));
        var second = rental.CompensateLateUnlock(unlockId, now, TimeSpan.FromSeconds(30));

        // Assert
        first.IsSuccess.ShouldBeTrue();
        second.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.UnlockFailed);
        rental.Commands.Count(c => c.Type == DeviceCommandTypes.Lock).ShouldBe(1);
        var lockRequested = rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<LockRequestedDomainEvent>();
        lockRequested.ExpiresAt.ShouldBe(now + TimeSpan.FromSeconds(30));
        rental.Events.Count(e => e.Type == RentalEventTypes.LateUnlockCompensated).ShouldBe(1);
    }

    [Fact]
    public void CompensateLateUnlock_WhenTheRentalIsActive_IsRefused()
    {
        // Arrange
        var rental = PendingUnlock(out var unlockId);
        rental.ConfirmUnlock(unlockId, null, _time.GetUtcNow());
        rental.DequeueDomainEvents();

        // Act
        var result = rental.CompensateLateUnlock(unlockId, _time.GetUtcNow(), TimeSpan.FromSeconds(30));

        // Assert
        result.Error.ShouldBe(RentalErrors.InvalidTransition);
        rental.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Transitions_EachWriteOneAuditEvent()
    {
        // Arrange
        var rental = PendingUnlock(out var unlockId);

        // Act
        rental.ConfirmUnlock(unlockId, null, _time.GetUtcNow());

        // Assert
        rental.Events.Select(e => e.Type).ShouldBe(
            [RentalEventTypes.Requested, RentalEventTypes.PaymentConfirmed, RentalEventTypes.UnlockConfirmed]);
    }

    private Rental PendingUnlock(out Guid unlockCommandId)
    {
        var rental = NewRental();
        rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);
        rental.DequeueDomainEvents();
        unlockCommandId = rental.Commands.Single().CommandId;
        return rental;
    }

    [Fact]
    public void RequestEnd_WhenActive_FixesTheEndAndSendsALockThatOutlivesTheWait()
    {
        var rental = ActiveRental();
        _time.Advance(TimeSpan.FromMinutes(3));
        var now = _time.GetUtcNow();

        var result = rental.RequestEnd(locationVerified: true, now, LockWait, LockTtl);

        result.IsSuccess.ShouldBeTrue();
        rental.Status.ShouldBe(RentalStatus.Ending);
        rental.EndedAt.ShouldBe(now);
        rental.EndDeadline.ShouldBe(now + LockWait);
        rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<LockRequestedDomainEvent>().ExpiresAt.ShouldBe(now + LockTtl);
    }

    [Fact]
    public void RequestEnd_WhenNotActive_IsRefused()
    {
        var rental = NewRental();

        var result = rental.RequestEnd(locationVerified: true, _time.GetUtcNow(), LockWait, LockTtl);

        result.Error.ShouldBe(RentalErrors.InvalidTransition);
    }

    [Fact]
    public void ConfirmLock_WhenEnding_CompletesOnceEvenIfRepeated()
    {
        var rental = ActiveRental();
        rental.RequestEnd(locationVerified: true, _time.GetUtcNow(), LockWait, LockTtl);
        var lockId = rental.Commands.Single(c => !c.IsUnlock).CommandId;
        rental.DequeueDomainEvents();

        rental.ConfirmLock(lockId, _time.GetUtcNow()).IsSuccess.ShouldBeTrue();
        rental.ConfirmLock(lockId, _time.GetUtcNow()).IsSuccess.ShouldBeTrue();

        rental.Status.ShouldBe(RentalStatus.Completed);
        rental.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<TripEndedDomainEvent>().LockConfirmed.ShouldBeTrue();
    }

    [Fact]
    public void ConfirmLock_AfterCompletingWithoutIt_RecordsItWithoutEndingAgain()
    {
        var rental = ActiveRental();
        rental.RequestEnd(locationVerified: false, _time.GetUtcNow(), LockWait, LockTtl);
        var lockId = rental.Commands.Single(c => !c.IsUnlock).CommandId;
        rental.CompleteWithoutLock(_time.GetUtcNow()).IsSuccess.ShouldBeTrue();
        rental.DequeueDomainEvents();

        rental.ConfirmLock(lockId, _time.GetUtcNow()).IsSuccess.ShouldBeTrue();

        rental.LockConfirmedAt.ShouldNotBeNull();
        rental.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(600, 10)]
    public void Estimate_ChargesTheUnlockFeeAndEveryStartedMinute(int seconds, long minutes)
    {
        var rental = ActiveRental();

        var estimate = rental.Estimate(_time.GetUtcNow() + TimeSpan.FromSeconds(seconds));

        estimate!.DurationSeconds.ShouldBe(seconds);
        estimate.FeeMinor.ShouldBe(rental.QuotedUnlockFeeMinor + (minutes * rental.QuotedPerMinuteMinor));
    }

    [Fact]
    public void Estimate_BeforeTheRideStarts_IsNull() => NewRental().Estimate(_time.GetUtcNow()).ShouldBeNull();

    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LockTtl = TimeSpan.FromHours(24);

    private Rental ActiveRental()
    {
        var rental = NewRental();
        rental.ConfirmPayment(_time.GetUtcNow(), UnlockTimeout);
        rental.ConfirmUnlock(rental.Commands[0].CommandId, startLocation: null, _time.GetUtcNow());
        rental.DequeueDomainEvents();
        return rental;
    }

    private Rental NewRental() => Rental.Request(UserId.New(), new VehicleId(Guid.CreateVersion7()), Quote, _time.GetUtcNow());
}
