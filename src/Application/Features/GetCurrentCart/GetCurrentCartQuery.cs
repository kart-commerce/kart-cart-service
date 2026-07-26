using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.GetCurrentCart;

/// <summary>
/// CART-1. <c>GET /v1/cart</c> — scoped implicitly to the caller's own identity, never a
/// <c>cartId</c> path parameter (a Cart is a per-owner singleton, ddd-model.md invariant 1).
/// Exactly one of <paramref name="UserId"/>/<paramref name="GuestSessionId"/> is set, resolved by
/// the endpoint from the JWT <c>sub</c> claim or the <c>X-Guest-Session-Id</c> header.
/// </summary>
public sealed record GetCurrentCartQuery(Guid? UserId, string? GuestSessionId) : IRequest<Result<CartResponse>>;
