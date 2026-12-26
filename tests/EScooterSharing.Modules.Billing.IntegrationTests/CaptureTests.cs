using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Billing.Payments;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Billing.IntegrationTests;

/// <summary>
/// Charging a ride (FR-PY-03, 04, 06): <c>TripEnded</c> through RabbitMQ, the capture job in the running host, and the
/// ways a provider can fail. The plan is 10.00 to unlock plus 3.50 a minute, with 100.00 held.
/// </summary>
[Collection(BillingApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class CaptureTests(BillingApiFixture fixture) : IAsyncLifetime
{
    private const long PreAuthMinor = 10_000;

    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "billing");
    private readonly BillingTestData _data = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakePaymentProvider Provider => fixture.Services.GetRequiredService<FakePaymentProvider>();

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task TripEnded_ChargesTheRideOnceEvenIfDeliveredSeveralTimes()
    {
        // Arrange
        var (held, planId) = await HoldAsync(UserId.New());
        var ended = Ended(held, planId, minutes: 10);

        // Act: the same event twice, then the same ride under a new event id
        await PublishAsync(ended);
        await PublishAsync(ended);
        await PublishAsync(ended with { EventId = Guid.CreateVersion7() });

        // Assert
        var payment = await WaitForAsync(held.RentalId, PaymentStatus.Captured);
        payment.AmountMinor.ShouldBe(4500);
        payment.TaxMinor.ShouldBe(750);
        payment.CapturedMinor.ShouldBe(4500);
        payment.DebtMinor.ShouldBe(0);
        Provider.CapturesOf(held.ProviderRef!).ShouldBe(1);
        Provider.CapturedMinor(held.ProviderRef!).ShouldBe(4500);
        Provider.IsHeld(held.ProviderRef!).ShouldBeFalse();
    }

    [Fact]
    public async Task Capture_WhenTheAnswerIsLost_AsksForTheStatusAndNeverChargesTwice()
    {
        // Arrange: the provider takes the money, but we only see a timeout (FR-PY-04)
        var (held, planId) = await HoldAsync(UserId.New());
        Provider.LoseCaptureAnswers(held.ProviderRef!, 1);

        // Act
        await PublishAsync(Ended(held, planId, minutes: 10));

        // Assert
        var payment = await WaitForAsync(held.RentalId, PaymentStatus.Captured);
        payment.CaptureAttempts.ShouldBe(1);
        Provider.CallsFor(Payment.CaptureKey(held.RentalId)).ShouldBe(1);
        Provider.CapturesOf(held.ProviderRef!).ShouldBe(1);
    }

    [Fact]
    public async Task Capture_WhenTheProviderIsDown_TriesAgainUntilItWorks()
    {
        // Arrange
        var (held, planId) = await HoldAsync(UserId.New());
        Provider.FailCaptures(held.ProviderRef!, 3);

        // Act
        await PublishAsync(Ended(held, planId, minutes: 10));

        // Assert
        var payment = await WaitForAsync(held.RentalId, PaymentStatus.Captured);
        payment.CaptureAttempts.ShouldBe(3);
        Provider.CapturesOf(held.ProviderRef!).ShouldBe(1);
    }

    [Fact]
    public async Task Capture_WhenSeveralJobsRunAtOnce_ChargesEachRideOnce()
    {
        // Arrange
        var rides = new List<(Payment Held, Guid PlanId)>();
        for (var i = 0; i < 10; i++)
        {
            rides.Add(await HoldAsync(UserId.New()));
        }

        // Act: the host's job plus three more, while the events arrive
        var publishing = Task.WhenAll(rides.Select(r => PublishAsync(Ended(r.Held, r.PlanId, minutes: 10))));
        await Task.WhenAll(publishing, RunJobAsync(), RunJobAsync(), RunJobAsync());

        // Assert
        foreach (var (held, _) in rides)
        {
            await WaitForAsync(held.RentalId, PaymentStatus.Captured);
            Provider.CapturesOf(held.ProviderRef!).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Capture_WhenTheRideCostsMoreThanWasHeld_TakesTheHoldAndRecordsTheRestAsDebt()
    {
        // Arrange
        var user = UserId.New();
        var (held, planId) = await HoldAsync(user);

        // Act: 30 minutes cost 115.00
        await PublishAsync(Ended(held, planId, minutes: 30));

        // Assert
        var payment = await WaitForAsync(held.RentalId, PaymentStatus.Captured);
        payment.CapturedMinor.ShouldBe(PreAuthMinor);
        payment.DebtMinor.ShouldBe(1500);
        (await HasDebtAsync(user)).ShouldBeTrue();
    }

    [Fact]
    public async Task Capture_WhenTheCardRefuses_ReleasesTheHoldAndRecordsTheWholePriceAsDebt()
    {
        // Arrange
        var user = UserId.New();
        var (held, planId) = await HoldAsync(user, FakePaymentProvider.CaptureDeclineToken);

        // Act
        await PublishAsync(Ended(held, planId, minutes: 10));

        // Assert
        var payment = await WaitForAsync(held.RentalId, PaymentStatus.CaptureFailed);
        payment.DebtMinor.ShouldBe(4500);
        payment.CapturedMinor.ShouldBe(0);
        Provider.IsHeld(held.ProviderRef!).ShouldBeFalse();
        (await HasDebtAsync(user)).ShouldBeTrue();
    }

    [Fact]
    public async Task GetPayment_ShowsTheRiderTheirChargeAndHidesItFromOthers()
    {
        // Arrange
        var (rider, userId) = await SignInAsync();
        var (other, _) = await SignInAsync();
        var (held, planId) = await HoldAsync(userId);
        await PublishAsync(Ended(held, planId, minutes: 10));
        await WaitForAsync(held.RentalId, PaymentStatus.Captured);
        var url = new Uri($"/payments/{held.RentalId}", UriKind.Relative);

        // Act
        var mine = await rider.GetStringAsync(url, Ct);
        var theirs = await other.GetAsync(url, Ct);

        // Assert
        mine.ShouldContain("\"status\":\"captured\"");
        mine.ShouldContain("\"amountMinor\":4500");
        theirs.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<(Payment Held, Guid PlanId)> HoldAsync(UserId user, string cardToken = FakePaymentProvider.VisaToken)
    {
        var plan = await _data.AddPlanAsync(vehicleTypeId: null, PreAuthMinor);
        await _data.AddCardAsync(user, cardToken);
        var requested = new RentalRequested
        {
            RentalId = Guid.CreateVersion7(),
            UserId = user.Value,
            VehicleId = Guid.CreateVersion7(),
            PricingPlanId = plan.Id.Value,
            OccurredAt = BillingTestData.LongAgo,
        };
        await PublishAsync(requested);
        return (await WaitForAsync(requested.RentalId, PaymentStatus.Authorized), plan.Id.Value);
    }

    private static TripEnded Ended(Payment held, Guid planId, int minutes) => new()
    {
        RentalId = held.RentalId,
        VehicleId = Guid.CreateVersion7(),
        UserId = held.UserId.Value,
        PricingPlanId = planId,
        StartedAt = BillingTestData.LongAgo,
        EndedAt = BillingTestData.LongAgo.AddMinutes(minutes),
        LocationVerified = true,
        LockConfirmed = true,
        OccurredAt = BillingTestData.LongAgo,
    };

    private async Task<Payment> WaitForAsync(Guid rentalId, PaymentStatus status) =>
        (await Eventually.UntilAsync(
            _ => _data.FindPaymentAsync(rentalId),
            p => p?.Status == status,
            Ct,
            because: $"the payment should become {status}"))!;

    private async Task<bool> HasDebtAsync(UserId user)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<Contracts.IBillingModuleApi>().HasOpenDebtAsync(user, Ct);
    }

    private async Task RunJobAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CaptureJob>().RunOnceAsync(TimeProvider.System.GetUtcNow(), Ct);
    }

    private async Task<(HttpClient Http, UserId UserId)> SignInAsync()
    {
        var http = fixture.CreateClient();
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery";
        (await http.PostAsJsonAsync("/auth/register", new { email, password, displayName = "Rider" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<TokenDto>(Ct))!.AccessToken;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var me = await http.GetFromJsonAsync<Me>("/users/me", Ct);
        return (http, new UserId(me!.Id));
    }

    private Task PublishAsync<T>(T message)
        where T : class =>
        fixture.Services.GetRequiredService<IBus>().Publish(message, Ct);

    private sealed record Me(Guid Id);

    private sealed record TokenDto(string AccessToken);
}
