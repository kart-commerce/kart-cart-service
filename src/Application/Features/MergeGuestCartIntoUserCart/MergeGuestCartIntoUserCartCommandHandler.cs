using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.MergeGuestCartIntoUserCart;

public sealed class MergeGuestCartIntoUserCartCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider,
    ILogger<MergeGuestCartIntoUserCartCommandHandler> logger)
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
            // Decision branch: a guest cart actually existed to fold in, vs. the no-op path below.
            logger.LogInformation(
                "Stage {Stage}: guest cart {GuestCartId} ({ItemCount} items) merged into user cart {UserCartId}",
                "GuestCartMergedIntoUserCart",
                guestCart.CartId,
                guestCart.Items.Count,
                userCart.CartId);

            userCart.MergeGuestCart(guestCart, now, request.ActingPrincipalId);
            dbContext.Carts.Remove(guestCart);
            await cache.RemoveAsync($"guest:{request.GuestSessionId}", cancellationToken);
        }
        else
        {
            logger.LogInformation(
                "Stage {Stage}: no guest cart found for session {GuestSessionId} — merge is a no-op for user cart {UserCartId}",
                "MergeNoOpNoGuestCart",
                request.GuestSessionId,
                userCart.CartId);
        }

        if (isNewUserCart)
        {
            dbContext.Carts.Add(userCart);
        }

        var response = await CartMutationCompleter.CompleteAsync(dbContext, cache, userCart, now, request.ActingPrincipalId, cancellationToken, logger);

        logger.LogInformation(
            "Stage {Stage}: merge-guest-cart step of NormalShoppingPurchaseJourney completed for user cart {UserCartId}",
            "MergeGuestCartStepCompleted",
            userCart.CartId);

        return Result.Success(response);
    }
}
