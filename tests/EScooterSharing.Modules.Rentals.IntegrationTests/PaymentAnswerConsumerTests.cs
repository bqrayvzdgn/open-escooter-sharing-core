using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Inbox;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Telemetry.Contracts.Commands;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>"What happens if Billing's answer arrives twice?" (CLAUDE.md): the scooter must get one unlock command.</summary>
[Collection(RentalsApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PaymentAnswerConsumerTests(RentalsApiFixture fixture) : IAsyncLifetime
{
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "rentals");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Consume_WhenPaymentAuthorizedArrivesTwice_SendsOneUnlock()
    {
        // Arrange: a rental waiting for its payment; the same event delivered twice (a lost broker ack)
        var rentalId = await StorePendingRentalAsync();
        var authorized = Authorized(rentalId);
        var counter = fixture.Services.GetRequiredService<ConsumedCounter>();
        var before = counter.Of<PaymentAuthorized>();

        // Act
        await PublishAsync(authorized);
        await PublishAsync(authorized);

        // Assert
        await Eventually.UntilAsync(_ => Task.FromResult(counter.Of<PaymentAuthorized>() - before), n => n >= 2, Ct, because: "both copies should be consumed");
        (await fixture.QueryRentalsAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == authorized.EventId, Ct))).ShouldBe(1);
        await AssertOneUnlockAsync(rentalId);
    }

    [Fact]
    public async Task Consume_WhenTheSameAnswerComesWithANewEventId_SendsOneUnlock()
    {
        // Arrange: a different EventId passes the Inbox, so the state machine has to refuse the second one
        var rentalId = await StorePendingRentalAsync();
        var first = Authorized(rentalId);
        var second = Authorized(rentalId);

        // Act
        await PublishAsync(first);
        await PublishAsync(second);

        // Assert
        await Eventually.UntilAsync(
            _ => fixture.QueryRentalsAsync(db => db.Set<InboxMessage>().CountAsync(m => m.MessageId == first.EventId || m.MessageId == second.EventId, Ct)),
            n => n == 2,
            Ct,
            because: "both events should be processed");
        await AssertOneUnlockAsync(rentalId);
    }

    [Fact]
    public async Task Consume_WhenAuthorizedArrivesAfterFailed_DoesNotUnlock()
    {
        // Arrange: Billing's answers overtake each other; the rental was already cancelled
        var rentalId = await StorePendingRentalAsync();
        await PublishAsync(new PaymentAuthorizationFailed { RentalId = rentalId, Reason = PaymentFailureReasons.Declined, OccurredAt = TimeProvider.System.GetUtcNow() });
        await Eventually.UntilAsync(_ => StatusAsync(rentalId), s => s == RentalStatus.Cancelled, Ct, because: "the failure should cancel the rental");

        // Act
        var late = Authorized(rentalId);
        await PublishAsync(late);

        // Assert
        await Eventually.UntilAsync(
            _ => fixture.QueryRentalsAsync(db => db.Set<InboxMessage>().AnyAsync(m => m.MessageId == late.EventId, Ct)),
            seen => seen,
            Ct,
            because: "the late answer should be processed");
        (await StatusAsync(rentalId)).ShouldBe(RentalStatus.Cancelled);
        (await fixture.OutboxForAsync<DeviceCommandRequested>(rentalId, Ct)).ShouldBeEmpty();
    }

    private async Task AssertOneUnlockAsync(Guid rentalId)
    {
        var rental = await fixture.QueryRentalsAsync(db => db.Rentals.AsNoTracking().Include(r => r.Commands).SingleAsync(r => r.Id == new RentalId(rentalId), Ct));
        rental.Status.ShouldBe(RentalStatus.UnlockPending);
        rental.Commands.ShouldHaveSingleItem();
        (await fixture.OutboxForAsync<DeviceCommandRequested>(rentalId, Ct)).ShouldHaveSingleItem();
        (await fixture.OutboxForAsync<VehicleReserved>(rentalId, Ct)).ShouldHaveSingleItem();
    }

    /// <summary>
    /// A rental in <c>payment_pending</c> stored without its <c>RentalRequested</c>, so Billing stays out and the test
    /// alone decides which answers arrive.
    /// </summary>
    private async Task<Guid> StorePendingRentalAsync()
    {
        var quote = new PriceQuote(Guid.CreateVersion7(), new Money(1000, "TRY"), new Money(350, "TRY"), new Money(10000, "TRY"));
        var rental = Rental.Request(UserId.New(), new VehicleId(Guid.CreateVersion7()), quote, TimeProvider.System.GetUtcNow());
        rental.DequeueDomainEvents();
        await fixture.QueryRentalsAsync(async db =>
        {
            db.Rentals.Add(rental);
            return await db.SaveChangesAsync(Ct);
        });
        return rental.Id.Value;
    }

    private Task<RentalStatus> StatusAsync(Guid rentalId) =>
        fixture.QueryRentalsAsync(db => db.Rentals.AsNoTracking().Where(r => r.Id == new RentalId(rentalId)).Select(r => r.Status).SingleAsync(Ct));

    private static PaymentAuthorized Authorized(Guid rentalId) => new()
    {
        RentalId = rentalId,
        AuthorizationId = $"auth_{Guid.NewGuid():N}",
        AmountMinor = 10000,
        Currency = "TRY",
        OccurredAt = TimeProvider.System.GetUtcNow(),
    };

    private Task PublishAsync<T>(T message)
        where T : class => fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);
}
