using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.AddCartItem;

/// <summary>
/// CART-2. <c>POST /v1/cart/items</c> — additive: adds <see cref="Quantity"/> onto an existing
/// line for <see cref="Sku"/>, or creates a new line if absent (ddd-model.md invariant 3).
/// <see cref="IfMatchVersion"/> is the optional <c>If-Match</c>/<c>CartVersion</c> precondition
/// (design-decisions.md's optimistic-concurrency decision).
/// </summary>
public sealed record AddCartItemCommand(
    Guid? UserId,
    string? GuestSessionId,
    string Sku,
    int Quantity,
    long? IfMatchVersion,
    string ActingPrincipalId) : IRequest<Result<CartResponse>>;
