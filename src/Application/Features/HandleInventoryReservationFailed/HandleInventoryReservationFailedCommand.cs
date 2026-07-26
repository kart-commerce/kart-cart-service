using MediatR;

namespace Kart.Cart.Application.Features.HandleInventoryReservationFailed;

/// <summary>
/// CART-7. Consumes <c>InventoryReservationFailed</c> (event-contract.md), a co-consumer
/// alongside Order. Handling is idempotent and pre-checkout-only (requirement-spec Decision D3):
/// flags every still-<c>Active</c> cart line item holding <see cref="Sku"/> as unavailable, a
/// no-op for any cart that has already checked out (ddd-model.md invariant 4).
///
/// <b>Resolution note (documented engineering default, not a literal implementation of
/// database-design.md's original "orderId -&gt; cart lookup" sketch):</b> the inbound event's
/// <c>orderId</c> field cannot be resolved to a specific cart anywhere in this service or any
/// upstream design doc - Cart has no dependency edge to Order in either direction
/// (architecture.md: "No dependency edge to Order exists ... in either direction"), never
/// receives or stores an <c>orderId</c> on checkout (api-contract.yaml's <c>CheckoutCart</c>
/// operation takes none), and no cross-service contract defines how Cart would obtain that
/// mapping. Resolving strictly by <see cref="Sku"/> instead - flagging every still-Active cart
/// that currently holds it - is the only interpretation this service can implement without
/// inventing an unspecified cross-service mechanism, and is still a faithful, idempotent
/// application of the underlying domain rule (ddd-model.md: "a cart line item is not a
/// reservation").
/// </summary>
public sealed record HandleInventoryReservationFailedCommand(string Sku) : IRequest;
