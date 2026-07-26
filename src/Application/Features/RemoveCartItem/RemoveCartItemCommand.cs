using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.RemoveCartItem;

/// <summary>CART-4. <c>DELETE /v1/cart/items/{sku}</c> — idempotent by standard REST DELETE
/// semantics: a no-op success whether or not the line (or the cart itself) was present.</summary>
public sealed record RemoveCartItemCommand(
    Guid? UserId,
    string? GuestSessionId,
    string Sku,
    long? IfMatchVersion,
    string ActingPrincipalId) : IRequest<Result>;
