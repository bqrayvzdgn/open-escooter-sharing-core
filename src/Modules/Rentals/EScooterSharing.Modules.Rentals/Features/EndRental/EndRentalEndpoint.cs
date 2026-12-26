using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Auth;
using EScooterSharing.Modules.Identity.Contracts;
using EScooterSharing.Modules.Rentals.Contracts;

namespace EScooterSharing.Modules.Rentals.Features.EndRental;

internal sealed class EndRentalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/rentals/{id:guid}/end", HandleAsync)
            .WithName("EndRental")
            .WithTags("Rentals")
            .WithSummary("End the ride; the lock follows asynchronously")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". The ride's end, and so its price, is fixed at this moment.
                Answers 202 with the rental in "ending"; poll GET /rentals/{id} until it is "completed". lockConfirmed is false
                when the ride completed without hearing from the scooter. Sending it again returns the same ride.
                422 rentals.ride_end_not_allowed: the scooter stands where rides may not end; the ride goes on.
                If the scooter's last position is too old to judge that, the ride ends with locationVerified false.
                Example response (202): {"id":"...","status":"ending","endedAt":"...","durationSeconds":312,
                "estimatedFeeMinor":3100,"locationVerified":true,"lockConfirmed":false, ...}
                """)
            .Produces<RentalResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(Guid id, ClaimsPrincipal principal, EndRentalHandler handler, CancellationToken cancellationToken)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId), new RentalId(id), cancellationToken);
        return result.IsFailure ? result.Error!.ToProblem() : Results.Accepted($"/rentals/{id}", result.Value);
    }
}
