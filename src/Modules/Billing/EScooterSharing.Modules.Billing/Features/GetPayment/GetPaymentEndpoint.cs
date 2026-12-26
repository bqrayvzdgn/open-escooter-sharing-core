using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Auth;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing.Features.GetPayment;

/// <param name="AmountMinor">The price of the ride, tax included; null until it has ended.</param>
internal sealed record PaymentResponse(
    Guid RentalId, PaymentStatus Status, long? AmountMinor, long? TaxMinor, long CapturedMinor, long DebtMinor, string? Currency);

internal sealed class GetPaymentHandler(BillingDbContext db)
{
    /// <summary>Someone else's payment is "not found", like someone else's rental.</summary>
    public async Task<Result<PaymentResponse>> HandleAsync(UserId userId, Guid rentalId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking()
            .SingleOrDefaultAsync(p => p.RentalId == rentalId && p.UserId == userId, cancellationToken);
        return payment is null
            ? BillingErrors.PaymentNotFound
            : new PaymentResponse(
                payment.RentalId, payment.Status, payment.AmountMinor, payment.TaxMinor, payment.CapturedMinor, payment.DebtMinor, payment.Currency);
    }
}

internal sealed class GetPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/payments/{rentalId:guid}", HandleAsync)
            .WithName("GetPayment")
            .WithTags("Payments")
            .WithSummary("Show what one of the signed-in rider's rides cost")
            .WithDescription("""
                Requires "Authorization: Bearer <access token>". Another rider's rental answers 404.
                Status: authorized (held) → capture_pending once the ride ends → captured, or capture_failed when the card
                refuses. debtMinor is what is still owed; a rider with debt cannot rent again.
                Example response: {"rentalId":"...","status":"captured","amountMinor":4500,"taxMinor":750,"capturedMinor":4500,
                "debtMinor":0,"currency":"TRY"}
                """)
            .Produces<PaymentResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization();
    }

    private static async Task<IResult> HandleAsync(Guid rentalId, ClaimsPrincipal principal, GetPaymentHandler handler, CancellationToken cancellationToken)
    {
        if (principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await handler.HandleAsync(UserId.From(userId), rentalId, cancellationToken);
        return result.IsFailure ? result.Error.ToProblem() : Results.Ok(result.Value);
    }
}
