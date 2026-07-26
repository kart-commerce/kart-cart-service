using MediatR;

namespace Kart.Cart.Application.Features.EraseUserCartDataOnUserDataErased;

/// <summary>
/// CART-8. Consumes <c>UserDataErased</c> (ADR-0016, event-contract.md, compliance-critical
/// tier). Hard-deletes every <c>Cart</c> row (Active or CheckedOut) owned by
/// <see cref="UserId"/> - overriding the normal-case CheckedOut retention (ddd-model.md
/// invariant 6) - plus its Redis cache entry and MongoDB read-model document. Idempotent: a
/// redelivered event for an already-erased user finds nothing to delete and is a no-op.
/// </summary>
public sealed record EraseUserCartDataOnUserDataErasedCommand(Guid UserId) : IRequest;
