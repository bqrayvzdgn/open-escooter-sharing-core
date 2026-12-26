using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using EScooterSharing.BuildingBlocks.Contracts;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging.Outbox;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.TestInfrastructure;

namespace EScooterSharing.Modules.Rentals.IntegrationTests;

/// <summary>A signed-in rider talking to the API over HTTP, like the mobile app.</summary>
internal sealed class Rider(HttpClient http, Guid userId)
{
    public HttpClient Http { get; } = http;

    public Guid UserId { get; } = userId;

    public Task<HttpResponseMessage> RentAsync(Guid vehicleId, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/rentals") { Content = JsonContent.Create(new { vehicleId }) };
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return Http.SendAsync(request, cancellationToken);
    }

    public async Task<RentalDto> GetRentalAsync(Guid rentalId, CancellationToken cancellationToken) =>
        (await Http.GetFromJsonAsync<RentalDto>($"/rentals/{rentalId}", cancellationToken))!;

    public Task<HttpResponseMessage> EndAsync(Guid rentalId, CancellationToken cancellationToken) =>
        Http.PostAsync(new Uri($"/rentals/{rentalId}/end", UriKind.Relative), content: null, cancellationToken);

    /// <summary>Polls GET /rentals/{id} until the rental reaches <paramref name="status"/>.</summary>
    public Task<RentalDto> WaitForStatusAsync(Guid rentalId, string status, CancellationToken cancellationToken) =>
        Eventually.UntilAsync(_ => GetRentalAsync(rentalId, cancellationToken), r => r.Status == status, cancellationToken, because: $"the rental should become {status}");
}

/// <summary>The fake payment provider's test cards (Billing keeps its provider internal).</summary>
internal static class TestCards
{
    public const string Visa = "tok_visa";

    /// <summary>Accepted as a card, declined at every pre-authorization.</summary>
    public const string Decline = "tok_decline";

    /// <summary>Accepts the hold and refuses to pay it.</summary>
    public const string CaptureDeclined = "tok_capture_declined";
}

internal sealed record RentalDto(Guid Id, Guid VehicleId, string Status, string Mode, long QuotedUnlockFeeMinor, long QuotedPerMinuteMinor, string Currency, DateTimeOffset? UnlockDeadline, string? FailureReason, DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt, long? DurationSeconds, long? EstimatedFeeMinor, bool? LocationVerified, bool? LockConfirmed);

internal static class RentalsTestHelpers
{
    private const string Password = "correct horse battery";

    /// <summary>Signs up a new rider and, unless <paramref name="cardToken"/> is null, adds that card.</summary>
    public static async Task<Rider> NewRiderAsync(this RentalsApiFixture fixture, string? cardToken, CancellationToken cancellationToken)
    {
        var http = fixture.CreateClient();
        var email = $"rider-{Guid.NewGuid():N}@example.com";
        (await http.PostAsJsonAsync("/auth/register", new { email, password = Password, displayName = "Rider" }, cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var login = await http.PostAsJsonAsync("/auth/login", new { email, password = Password }, cancellationToken);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await login.Content.ReadFromJsonAsync<TokenDto>(cancellationToken))!.AccessToken;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (cardToken is not null)
        {
            (await http.PostAsJsonAsync("/payment-methods", new { token = cardToken }, cancellationToken)).IsSuccessStatusCode.ShouldBeTrue();
        }

        var me = (await http.GetFromJsonAsync<MeDto>("/users/me", cancellationToken))!;
        return new Rider(http, me.Id);
    }

    /// <summary>The RFC 9457 <c>type</c> field, which carries the error code.</summary>
    public static async Task<string?> ProblemTypeAsync(this HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return json.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }

    public static async Task<T> QueryRentalsAsync<T>(this RentalsApiFixture fixture, Func<RentalsDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<RentalsDbContext>());
    }

    /// <summary>Rentals' Outbox rows of one event type that mention <paramref name="id"/> (jsonb, so matched here, not in SQL).</summary>
    public static async Task<List<OutboxMessage>> OutboxForAsync<TEvent>(this RentalsApiFixture fixture, Guid id, CancellationToken cancellationToken)
    {
        var type = IntegrationEventSerializer.TypeName(typeof(TEvent));
        var rows = await fixture.QueryRentalsAsync(db => db.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type == type).ToListAsync(cancellationToken));
        return [.. rows.Where(m => m.Payload.Contains(id.ToString(), StringComparison.Ordinal))];
    }

    private sealed record TokenDto(string AccessToken);

    private sealed record MeDto(Guid Id);
}
