using Kart.Cart.Application.Common.Models;

namespace Kart.Cart.Application.Common.Interfaces;

/// <summary>
/// Redis cache-aside in front of the MongoDB read model (database-design.md's amended "Cache
/// (Redis)" section) — <c>GET /v1/cart</c>'s hot path. Every mutating endpoint proactively calls
/// <see cref="SetAsync"/> with its own fresh PostgreSQL result so a same-session follow-up read
/// is a cache hit on fresh data; a cache miss falls back to the MongoDB read model, never to
/// PostgreSQL directly (that would defeat the point of the read-side split at high throughput).
/// </summary>
public interface ICartCacheService
{
    Task<CartResponse?> GetAsync(string ownerKey, CancellationToken cancellationToken);

    /// <summary>Sliding TTL — 30 days idle for a <c>user:*</c> key, 7 days idle for a
    /// <c>guest:*</c> key (requirement-spec Decision D1), reset on every read or write.</summary>
    Task SetAsync(CartResponse cart, CancellationToken cancellationToken);

    Task RemoveAsync(string ownerKey, CancellationToken cancellationToken);
}
