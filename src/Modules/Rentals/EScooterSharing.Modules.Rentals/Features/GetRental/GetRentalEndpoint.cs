using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Auth;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;
using EScooterSharing.Modules.Rentals.Domain;
using EScooterSharing.Modules.Rentals.Infrastructure;

namespace EScooterSharing.Modules.Rentals.Features.GetRental;

internal sealed class GetRentalHandler(RentalsDbContext db, TimeProvider timeProvider)
{
    /// <summary>Someone else's rental is "not found", not "forbidden": whether it exists is none of their business.</summary>
    public async Task<Result<RentalResponse>> HandleAsync(UserId userId, RentalId rentalId, CancellationToken cancellationToken)
    {
        var rental = await db.Rentals.AsNoTracking().SingleOrDefaultAsync(r => r.Id == rentalId && r.UserId == userId, cancellationToken);
        return rental is null ? RentalErrors.RentalNotFound : RentalResponse.From(rental, timeProvider.GetUtcNow());
    }
}

internal sealed class GetRentalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/rentals/{id:guid}", HandleAsync)
            .WithName("GetRental")
            .WithTags("Rentals")
            .WithSummary("Show one of the signed-in rider's rentals (poll this after POST /rentals)")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". Another rider's rental answers 404.
                Status: payment_pending → unlock_pending → active once the scooter confirms the unlock (startedAt is set);
                active → ending → completed once POST /rentals/{id}/end is accepted.
                durationSeconds and estimatedFeeMinor (unlock fee plus started minutes) follow the ride from its start.
                unlock_failed (failureReason "timeout" or "rejected") without an ack before unlockDeadline; cancelled if the payment fails.
                Example response: {"id":"...","vehicleId":"...","status":"active","mode":"instant","quotedUnlockFeeMinor":1000,
                "quotedPerMinuteMinor":350,"currency":"TRY","requestedAt":"...","unlockDeadline":"...","failureReason":null,"startedAt":"..."}
                """)
            .Produces<RentalResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(Guid id, ClaimsPrincipal principal, GetRentalHandler handler, CancellationToken cancellationToken)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId), new RentalId(id), cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
