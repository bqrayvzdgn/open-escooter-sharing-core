using EScooterSharing.Modules.Identity.Contracts;

namespace EScooterSharing.Modules.Rentals.Domain;

/// <summary>
/// A row of <c>rentals.idempotency_keys</c>: the answer given to the first request that carried this key, replayed
/// for every later request with the same key (§9.1 "double tap", K29).
/// </summary>
internal sealed class IdempotencyKey
{
    public const int MaxKeyLength = 100;

    /// <summary>SHA-256 as lowercase hex.</summary>
    public const int HashLength = 64;

    public IdempotencyKey(UserId userId, string key, string requestHash, int responseStatus, string responseBody, DateTimeOffset createdAt)
    {
        UserId = userId;
        Key = key;
        RequestHash = requestHash;
        ResponseStatus = responseStatus;
        ResponseBody = responseBody;
        CreatedAt = createdAt;
    }

    /// <summary>Keys are per user: two riders may happen to pick the same key.</summary>
    public UserId UserId { get; private set; }

    public string Key { get; private set; }

    /// <summary>The same key with a different request body is a client bug, not a retry.</summary>
    public string RequestHash { get; private set; }

    public int ResponseStatus { get; private set; }

    public string ResponseBody { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
