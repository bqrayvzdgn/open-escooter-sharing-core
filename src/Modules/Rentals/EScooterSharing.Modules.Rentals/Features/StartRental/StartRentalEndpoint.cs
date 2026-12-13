using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Auth;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Rentals.Features.StartRental;

internal sealed class StartRentalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/rentals", HandleAsync)
            .WithName("StartRental")
            .WithTags("Rentals")
            .WithSummary("Rent a vehicle; the unlock follows asynchronously")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>" and an "Idempotency-Key" header (any unique string, e.g. a UUID):
                sending the same request again with the same key returns the first answer instead of renting twice.
                Answers 202 with the rental in "payment_pending"; poll GET /rentals/{id} until it is "unlock_pending"
                (payment held, unlock sent) or "cancelled" (payment failed, see failureReason).
                409 rentals.vehicle_already_rented: someone else won the race for this vehicle (ARCHITECTURE.md §9.1).
                422 rentals.ride_start_not_allowed: the vehicle stands where rides may not start (zone rules).
                Example: POST /rentals {"vehicleId":"..."}  (Idempotency-Key: 6f1c...)
                Example response (202): {"id":"...","vehicleId":"...","status":"payment_pending","mode":"instant",
                "quotedUnlockFeeMinor":1000,"quotedPerMinuteMinor":350,"currency":"TRY","requestedAt":"...","unlockDeadline":null,"failureReason":null}
                """)
            .Produces<RentalResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(
        StartRentalRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        ClaimsPrincipal principal,
        StartRentalHandler handler,
        CancellationToken cancellationToken)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId), idempotencyKey, request, cancellationToken);
        return result.IsFailure
            ? result.Error.ToProblem()
            : Results.Accepted($"/rentals/{result.Value.Rental.Id}", result.Value.Rental);
    }
}
