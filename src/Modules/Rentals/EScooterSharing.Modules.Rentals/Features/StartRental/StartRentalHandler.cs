using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
/// clear early answer; the guarantee that a vehicle is never rented twice comes from Fleet's allocation,
/// written in the same transaction as the rental (ADR-006).
/// </summary>
internal sealed partial class StartRentalHandler(
    RentalsDbContext db,
    IFleetModuleApi fleet,
    IFleetAllocationApi allocations,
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

        // Whether it is free and fit to ride is decided by the allocation, under a lock; asking here would only guess.
        if (vehicle.LastLocation is not { } location)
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

        if (await billing.HasOpenDebtAsync(userId, cancellationToken))
        {
            return RentalErrors.DebtOutstanding;
        }

        return await InsertAsync(userId, key, requestHash, vehicleId, quote, cancellationToken);
    }

    /// <summary>
    /// The key row, the rental and the vehicle's allocation go in one transaction. A second request with the same key
    /// waits on the key's primary key until the first commits and then fails; one by the same user waits on the partial
    /// unique index the same way; one for the same vehicle waits on the vehicle's row lock in Fleet (ADR-006). The
    /// rental is inserted before the vehicle is asked for, so that a repeated request gets the stored answer and not
    /// "already rented".
    /// </summary>
    private async Task<Result<StartRentalResult>> InsertAsync(
        UserId userId, string key, string requestHash, VehicleId vehicleId, PriceQuote quote, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var rental = Rental.Request(userId, vehicleId, quote, now);
        var response = RentalResponse.From(rental, now);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.IdempotencyKeys.Add(new IdempotencyKey(userId, key, requestHash, StatusCodes202, JsonSerializer.Serialize(response, StoredJson), now));
        db.Rentals.Add(rental);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            // The transaction is aborted after a failed statement; end it before reading again.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            // Whatever index fired first, a stored answer for this key means it was the same request twice.
            if (await ReplayAsync(userId, key, requestHash, cancellationToken) is { } replay)
            {
                return replay;
            }

            return unique.ConstraintName == RentalConfiguration.OpenUserIndexName
                ? RentalErrors.UserHasOpenRental
                : throw new InvalidOperationException($"Unexpected unique violation on '{unique.ConstraintName}'.", ex);
        }

        var allocated = await allocations.AllocateAsync(
            vehicleId, AllocationOwner.Rental(rental.Id.Value), transaction.GetDbTransaction(), cancellationToken);
        if (allocated != AllocationResult.Allocated)
        {
            // Nothing of this request survives: rental, key and outbox message roll back together.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            LogRefused(logger, vehicleId.Value, allocated);
            return allocated switch
            {
                AllocationResult.HeldByAnother => RentalErrors.VehicleAlreadyRented,
                AllocationResult.VehicleNotFound => RentalErrors.VehicleNotFound,
                _ => RentalErrors.VehicleNotAvailable,
            };
        }

        await transaction.CommitAsync(cancellationToken);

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Rental request for vehicle {VehicleId} refused: {Result}")]
    private static partial void LogRefused(ILogger logger, Guid vehicleId, AllocationResult result);
}
