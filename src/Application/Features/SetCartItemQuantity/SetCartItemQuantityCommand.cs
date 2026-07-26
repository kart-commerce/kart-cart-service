using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.SetCartItemQuantity;

/// <summary>
/// CART-3. <c>PUT /v1/cart/items/{sku}</c> — idempotently sets a line's quantity to an exact
/// value (replaces, not additive), creating the line if absent.
/// </summary>
public sealed record SetCartItemQuantityCommand(
    Guid? UserId,
    string? GuestSessionId,
    string Sku,
    int Quantity,
    long? IfMatchVersion,
    string ActingPrincipalId) : IRequest<Result<CartResponse>>;
