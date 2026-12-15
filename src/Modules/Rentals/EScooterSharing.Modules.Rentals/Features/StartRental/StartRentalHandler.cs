using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Billing.Contracts;
using EScooterSharing.Modules.Fleet.Contracts;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;
using EScooterSharing.Modules.Zones.Contracts;

namespace EScooterSharing.Modules.Rentals.Features.StartRental;

internal sealed record StartRentalRequest(Guid VehicleId);

/// <param name="Replayed">True when the answer is the stored one of an earlier request with the same key.</param>
internal sealed record StartRentalResult(RentalResponse Rental, bool Replayed);

/// <summary>
/// <c>POST /rentals</c> (ARCHITECTURE.md §8.2, §9.1). The checks against Fleet, Zones and Billing give the rider a
/// clear early answer; the guarantee that a vehicle is never rented twice comes from the database (K6): the INSERT
/// itself either wins or fails on a partial unique index.
/// </summary>
internal sealed partial class StartRentalHandler(
    RentalsDbContext db,
    IFleetModuleApi fleet,
    IZonesModuleApi zones,
    IBillingModuleApi billing,
    TimeProvider timeProvider,
    ILogger<StartRentalHandler> logger)
{
    /// <summary>The stored response body: the same JSON shape the API returns.</summary>
    private static readonly JsonSerializerOptions StoredJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public async Task<Result<StartRentalResult>> HandleAsync(UserId userId, string? idempotencyKey, StartRentalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await StartAsync(userId, idempotencyKey?.Trim(), request, cancellationToken);
        RentalsTelemetry.Requests.Add(1, new KeyValuePair<string, object?>(
            "outcome", result.IsFailure ? result.Error!.Code : result.Value.Replayed ? "replayed" : "accepted"));
        return result;
    }

    private async Task<Result<StartRentalResult>> StartAsync(UserId userId, string? key, StartRentalRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(key) || key.Length > IdempotencyKey.MaxKeyLength)
        {
            return RentalErrors.IdempotencyKeyRequired;
        }

        var requestHash = Hash(request);
        if (await ReplayAsync(userId, key, requestHash, cancellationToken) is { } replay)
        {
            return replay;
        }

        var vehicleId = new VehicleId(request.VehicleId);
        var vehicle = await fleet.GetVehicleAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return RentalErrors.VehicleNotFound;
        }

        if (!vehicle.IsAvailable || vehicle.LastLocation is not { } location)
        {
            return RentalErrors.VehicleNotAvailable;
        }

        // K15: check the start zone before storing anything, so a rider never sees a rental that is then taken back.
        // The vehicle's own last position is used, taken exactly (the GPS tolerance is for ending only, §9.3).
        var zone = await zones.EvaluateAsync(location, accuracyM: 0, vehicle.VehicleTypeId, cancellationToken);
        if (!zone.RideStartAllowed)
        {
            return RentalErrors.RideStartNotAllowed;
        }

        var quote = await billing.GetQuoteAsync(vehicle.VehicleTypeId, cancellationToken);
        if (quote is null)
        {
            return RentalErrors.PricingUnavailable;
        }

        if (!await billing.HasValidPaymentMethodAsync(userId, cancellationToken))
        {
            return RentalErrors.PaymentMethodRequired;
        }

        return await InsertAsync(userId, key, requestHash, vehicleId, quote, cancellationToken);
    }

    /// <summary>
    /// The key row and the rental go in one transaction. A second request with the same key waits on the key's
    /// primary key until the first commits and then fails; one for the same vehicle or user waits on the partial
    /// unique index the same way. Either failure is turned into the right answer below.
    /// </summary>
    private async Task<Result<StartRentalResult>> InsertAsync(
        UserId userId, string key, string requestHash, VehicleId vehicleId, PriceQuote quote, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var rental = Rental.Request(userId, vehicleId, quote, now);
        var response = RentalResponse.From(rental);

        db.IdempotencyKeys.Add(new IdempotencyKey(userId, key, requestHash, StatusCodes202, JsonSerializer.Serialize(response, StoredJson), now));
        db.Rentals.Add(rental);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            db.ChangeTracker.Clear();

            // Whatever index fired first, a stored answer for this key means it was the same request twice.
            if (await ReplayAsync(userId, key, requestHash, cancellationToken) is { } replay)
            {
                return replay;
            }

            LogRaceLost(logger, vehicleId.Value, unique.ConstraintName);
            return unique.ConstraintName switch
            {
                RentalConfiguration.OpenVehicleIndexName => RentalErrors.VehicleAlreadyRented,
                RentalConfiguration.OpenUserIndexName => RentalErrors.UserHasOpenRental,
                _ => throw new InvalidOperationException($"Unexpected unique violation on '{unique.ConstraintName}'.", ex),
            };
        }

        LogRequested(logger, rental.Id.Value, vehicleId.Value);
        return new StartRentalResult(response, Replayed: false);
    }

    private async Task<Result<StartRentalResult>?> ReplayAsync(UserId userId, string key, string requestHash, CancellationToken cancellationToken)
    {
        var stored = await db.IdempotencyKeys.AsNoTracking()
            .SingleOrDefaultAsync(k => k.UserId == userId && k.Key == key, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        if (stored.RequestHash != requestHash)
        {
            return RentalErrors.IdempotencyKeyReused;
        }

        var response = JsonSerializer.Deserialize<RentalResponse>(stored.ResponseBody, StoredJson)
            ?? throw new InvalidOperationException("A stored idempotent response is empty.");
        return new StartRentalResult(response, Replayed: true);
    }

    /// <summary>The request as a stable string, hashed: the same key with another vehicle is refused, not replayed.</summary>
    private static string Hash(StartRentalRequest request) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"POST /rentals vehicleId={request.VehicleId:D}")));

    private const int StatusCodes202 = 202;

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental {RentalId} requested for vehicle {VehicleId}")]
    private static partial void LogRequested(ILogger logger, Guid rentalId, Guid vehicleId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental request for vehicle {VehicleId} lost the race ({Constraint})")]
    private static partial void LogRaceLost(ILogger logger, Guid vehicleId, string? constraint);
}
