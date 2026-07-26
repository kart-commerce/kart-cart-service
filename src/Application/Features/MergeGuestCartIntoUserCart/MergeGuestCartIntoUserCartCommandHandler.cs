using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.MergeGuestCartIntoUserCart;

public sealed class MergeGuestCartIntoUserCartCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<MergeGuestCartIntoUserCartCommand, Result<CartResponse>>
{
    public async Task<Result<CartResponse>> Handle(MergeGuestCartIntoUserCartCommand request, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;

        var userCart = await CartLookup.FindActiveByUserAsync(dbContext, request.UserId, cancellationToken);
        var isNewUserCart = userCart is null;
        userCart ??= Domain.Entities.Cart.CreateForUser(request.UserId, now, request.ActingPrincipalId);

        var guestCart = await CartLookup.FindActiveByGuestAsync(dbContext, request.GuestSessionId, cancellationToken);
        if (guestCart is not null)
        {
            userCart.MergeGuestCart(guestCart, now, request.ActingPrincipalId);
            dbContext.Carts.Remove(guestCart);
            await cache.RemoveAsync($"guest:{request.GuestSessionId}", cancellationToken);
        }

        if (isNewUserCart)
        {
            dbContext.Carts.Add(userCart);
        }

        var response = await CartMutationCompleter.CompleteAsync(dbContext, cache, userCart, now, request.ActingPrincipalId, cancellationToken);
        return Result.Success(response);
    }
}
