using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.CheckoutCart;

/// <summary>
/// CART-6. <c>POST /v1/cart/checkout</c> — transitions <c>CartStatus</c> Active -&gt; CheckedOut
/// (terminal, ddd-model.md invariant 4) and publishes <c>CartCheckedOut</c> via the Transactional
/// Outbox in the same transaction (design-decisions.md). Logged-in-only flow
/// (database-design.md's <c>cart_outbox_events.created_by</c> comment) — a guest must merge into
/// a logged-in cart (CART-5) before checking out. Naturally idempotent: repeating this on an
/// already-CheckedOut cart is a no-op returning the same terminal state, never re-publishing.
/// </summary>
public sealed record CheckoutCartCommand(Guid UserId, string ActingPrincipalId) : IRequest<Result<CartResponse>>;
