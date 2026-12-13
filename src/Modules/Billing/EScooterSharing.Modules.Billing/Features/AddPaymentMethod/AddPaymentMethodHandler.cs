using Microsoft.EntityFrameworkCore;
using Npgsql;
using EScooterSharing.BuildingBlocks.Domain;
using EScooterSharing.Modules.Billing.Domain;
using EScooterSharing.Modules.Billing.Infrastructure;
using EScooterSharing.Modules.Billing.Payments;
using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Billing.Features.AddPaymentMethod;

internal sealed record AddPaymentMethodRequest(string? Token);

/// <param name="Created">False when the card was already registered and the existing row is returned.</param>
internal sealed record AddPaymentMethodResult(PaymentMethodResponse PaymentMethod, bool Created);

internal sealed class AddPaymentMethodHandler(BillingDbContext db, IPaymentProvider provider, TimeProvider timeProvider)
{
    public async Task<Result<AddPaymentMethodResult>> HandleAsync(UserId userId, AddPaymentMethodRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var token = request.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > PaymentMethod.MaxTokenLength)
        {
            return BillingErrors.InvalidCardToken;
        }

        // Adding the same card again is not an error: the client may have retried after a lost response.
        if (await FindAsync(userId, token, cancellationToken) is { } existing)
        {
            return new AddPaymentMethodResult(PaymentMethodResponse.From(existing), Created: false);
        }

        if (await provider.DescribeCardAsync(token, cancellationToken) is not { } card)
        {
            return BillingErrors.InvalidCardToken;
        }

        var now = timeProvider.GetUtcNow();
        await Customers.EnsureAsync(db, userId, now, cancellationToken);
        var isFirst = !await db.PaymentMethods.AnyAsync(m => m.UserId == userId, cancellationToken);
        var method = PaymentMethod.Add(userId, token, card.Brand, card.Last4, isDefault: isFirst, now);
        db.PaymentMethods.Add(method);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent request added the same card (or the first card) a moment earlier.
            db.ChangeTracker.Clear();
            return await FindAsync(userId, token, cancellationToken) is { } winner
                ? new AddPaymentMethodResult(PaymentMethodResponse.From(winner), Created: false)
                : BillingErrors.ConcurrentUpdate;
        }

        return new AddPaymentMethodResult(PaymentMethodResponse.From(method), Created: true);
    }

    private Task<PaymentMethod?> FindAsync(UserId userId, string token, CancellationToken cancellationToken) =>
        db.PaymentMethods.AsNoTracking().SingleOrDefaultAsync(m => m.UserId == userId && m.ProviderToken == token, cancellationToken);
}
