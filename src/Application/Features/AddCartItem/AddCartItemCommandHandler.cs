using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.AddCartItem;

public sealed class AddCartItemCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider,
    ILogger<AddCartItemCommandHandler> logger)
    : IRequestHandler<AddCartItemCommand, Result<CartResponse>>
{
    public async Task<Result<CartResponse>> Handle(AddCartItemCommand request, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;

        var cart = request.UserId is not null
            ? await CartLookup.FindActiveByUserAsync(dbContext, request.UserId.Value, cancellationToken)
            : await CartLookup.FindActiveByGuestAsync(dbContext, request.GuestSessionId!, cancellationToken);

        var isNewCart = cart is null;
        cart ??= request.UserId is not null
            ? Domain.Entities.Cart.CreateForUser(request.UserId.Value, now, request.ActingPrincipalId)
            : Domain.Entities.Cart.CreateForGuest(request.GuestSessionId!, now, request.ActingPrincipalId);

        if (!isNewCart && request.IfMatchVersion is { } expectedVersion && cart.Version != expectedVersion)
        {
            logger.LogWarning(
                "Stage {Stage}: add-to-cart rejected for cart {CartId}, sku {Sku} — version conflict (expected {ExpectedVersion}, actual {ActualVersion})",
                "CartVersionConflict",
                cart.CartId,
                request.Sku,
                expectedVersion,
                cart.Version);
            return Result.Failure<CartResponse>(Error.Custom("version_conflict", "The cart has changed since it was last read; retry after a fresh GET."));
        }

        var mutationResult = cart.AddOrIncrementItem(request.Sku, request.Quantity, now, request.ActingPrincipalId);
        if (mutationResult.IsFailure)
        {
            logger.LogWarning(
                "Stage {Stage}: add-to-cart rejected for cart {CartId}, sku {Sku} — {ErrorCode}: {ErrorMessage}",
                "AddToCartRejected",
                cart.CartId,
                request.Sku,
                mutationResult.Error.Code,
                mutationResult.Error.Message);
            return Result.Failure<CartResponse>(mutationResult.Error);
        }

        if (isNewCart)
        {
            dbContext.Carts.Add(cart);
        }

        var response = await CartMutationCompleter.CompleteAsync(dbContext, cache, cart, now, request.ActingPrincipalId, cancellationToken, logger);

        logger.LogInformation(
            "Stage {Stage}: add-to-cart step of NormalShoppingPurchaseJourney completed for cart {CartId}, sku {Sku}",
            "AddToCartStepCompleted",
            cart.CartId,
            request.Sku);

        return Result.Success(response);
    }
}
