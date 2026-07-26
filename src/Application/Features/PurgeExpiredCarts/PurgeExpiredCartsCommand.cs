using MediatR;

namespace Kart.Cart.Application.Features.PurgeExpiredCarts;

/// <summary>
/// CART-9. Scheduled soft-expiry purge (requirement-spec Decision D1): deletes any
/// <c>Active</c>-status cart whose <c>updated_at</c> is older than its owner type's sliding
/// window plus the 30-day PostgreSQL soft-expiry grace window - 60 days total for a
/// <c>user_id</c>-owned cart, 37 days for a <c>guest_session_id</c>-owned cart
/// (database-design.md's Soft-Expiry Purge Job section). Never touches a CheckedOut cart
/// (ddd-model.md invariant 4 governs those). Returns the number of carts purged.
/// </summary>
public sealed record PurgeExpiredCartsCommand : IRequest<int>;
