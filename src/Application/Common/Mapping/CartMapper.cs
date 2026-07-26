using Kart.Cart.Application.Common.Models;

namespace Kart.Cart.Application.Common.Mapping;

/// <summary>
/// Single source of truth for projecting the PostgreSQL write-model aggregate into the shape
/// shared by the MongoDB read model, the Redis cache-aside value, and the API response
/// (<see cref="CartResponse"/>'s own doc comment). Used by every command handler building an
/// immediate response and by <c>Infrastructure/Messaging/ReadModelProjectionHostedService</c>
/// rebuilding the Mongo projection — the read model "must be rebuildable from the PostgreSQL
/// write model" (database-design.md), and this is the one place that rebuild logic lives.
/// </summary>
public static class CartMapper
{
    public static CartResponse ToResponse(Domain.Entities.Cart cart) => new(
        CartId: cart.CartId,
        OwnerKey: cart.OwnerKey,
        OwnerType: cart.OwnerType.ToString(),
        Status: cart.Status.ToString(),
        Version: cart.Version,
        Items: cart.Items
            .Select(i => new CartLineItemResponse(i.Sku, i.Quantity, i.Availability.ToString()))
            .ToList(),
        LastUpdatedAt: cart.UpdatedAt);
}
