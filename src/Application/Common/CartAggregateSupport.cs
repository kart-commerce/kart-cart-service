using System.Text.Json;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Common;

/// <summary>Shared owner-scoped lookup used by every command handler that acts on "the caller's
/// own active cart" (CART-2 through CART-7) — one place for the query shape backed by
/// <c>uq_carts_user_active</c>/<c>uq_carts_guest_active</c> (database-design.md).</summary>
internal static class CartLookup
{
    public static Task<Domain.Entities.Cart?> FindActiveByUserAsync(ICartDbContext dbContext, Guid userId, CancellationToken cancellationToken) =>
        dbContext.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.UserId == userId && c.Status == CartStatus.Active, cancellationToken);

    public static Task<Domain.Entities.Cart?> FindActiveByGuestAsync(ICartDbContext dbContext, string guestSessionId, CancellationToken cancellationToken) =>
        dbContext.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.GuestSessionId == guestSessionId && c.Status == CartStatus.Active, cancellationToken);

    /// <summary>
    /// CART-6's idempotent-repeat-checkout path: <c>uq_carts_user_active</c> guarantees at most
    /// one Active cart per user, but a user can accumulate many historical CheckedOut carts over
    /// time, so "the cart to treat as already-checked-out for this repeat call" is the most
    /// recently updated one, not an arbitrary one.
    ///
    /// Ordered client-side, not via ORDER BY: this set is always tiny (a user checks out
    /// infrequently), and SQLite (this repo's own integration tests) cannot translate ORDER BY
    /// over DateTimeOffset server-side — the identical constraint the Outbox relay and read-model
    /// projector's own polling queries already work around the same way.
    /// </summary>
    public static async Task<Domain.Entities.Cart?> FindMostRecentCheckedOutByUserAsync(ICartDbContext dbContext, Guid userId, CancellationToken cancellationToken)
    {
        var checkedOutCarts = await dbContext.Carts
            .Include(c => c.Items)
            .Where(c => c.UserId == userId && c.Status == CartStatus.CheckedOut)
            .ToListAsync(cancellationToken);

        return checkedOutCarts.OrderByDescending(c => c.UpdatedAt).FirstOrDefault();
    }
}

/// <summary>
/// Shared post-mutation completion: writes the internal <see cref="Domain.Entities.OutboxEvent.CartMutated"/>
/// marker (so the read-model projector picks this write up, database-design.md's amendment),
/// commits, maps to the wire/read-model shape, and proactively refreshes the Redis cache-aside
/// entry so a same-session follow-up <c>GET /v1/cart</c> is a hit on fresh data (design-decisions.md's
/// amended caching decision). Factored once rather than duplicated across five command handlers.
/// </summary>
internal static class CartMutationCompleter
{
    public static async Task<CartResponse> CompleteAsync(
        ICartDbContext dbContext,
        ICartCacheService cache,
        Domain.Entities.Cart cart,
        DateTimeOffset now,
        string actor,
        CancellationToken cancellationToken,
        ILogger? logger = null)
    {
        var mutatedEvent = Domain.Entities.OutboxEvent.Create(
            cart.CartId,
            Domain.Entities.OutboxEvent.CartMutated,
            JsonSerializer.Serialize(new { cartId = cart.CartId }),
            now,
            actor);
        dbContext.OutboxEvents.Add(mutatedEvent);

        await dbContext.SaveChangesAsync(cancellationToken);

        // Checkpoint-logging taxonomy stages 6/7 ("<Entity>Persisted" + "<Event>OutboxEventEnqueued")
        // — one line here since every add/set/remove/merge handler funnels through this single
        // choke point (CartMutationCompleter's own doc comment above) rather than duplicating the
        // log per handler.
        logger?.LogInformation(
            "Stage {Stage}: cart {CartId} persisted, outbox event {EventId} ({EventType}) enqueued",
            "CartPersistedOutboxEventEnqueued",
            cart.CartId,
            mutatedEvent.Id,
            Domain.Entities.OutboxEvent.CartMutated);

        var response = CartMapper.ToResponse(cart);
        await cache.SetAsync(response, cancellationToken);
        return response;
    }
}
