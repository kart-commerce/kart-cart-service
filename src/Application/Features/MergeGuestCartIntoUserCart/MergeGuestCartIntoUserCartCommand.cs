using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.MergeGuestCartIntoUserCart;

/// <summary>
/// CART-5. <c>POST /v1/cart/merge</c> — merges the guest cart identified by
/// <see cref="GuestSessionId"/> into the caller's logged-in cart (requirement-spec Decision D2):
/// sum-on-overlap, union-on-distinct, capped at <see cref="Domain.Entities.Cart.MaxLineItems"/>.
/// Naturally idempotent: a successfully merged guest cart is deleted, so a retried call finds
/// nothing to fold in and returns the already-merged cart unchanged.
/// </summary>
public sealed record MergeGuestCartIntoUserCartCommand(
    Guid UserId,
    string GuestSessionId,
    string ActingPrincipalId) : IRequest<Result<CartResponse>>;
