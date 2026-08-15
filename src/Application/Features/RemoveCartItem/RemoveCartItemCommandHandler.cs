using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Shared.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.RemoveCartItem;

public sealed class RemoveCartItemCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider,
    ILogger<RemoveCartItemCommandHandler> logger)
    : IRequestHandler<RemoveCartItemCommand, Result>
{
    public async Task<Result> Handle(RemoveCartItemCommand request, CancellationToken cancellationToken)
    {
        var cart = request.UserId is not null
            ? await CartLookup.FindActiveByUserAsync(dbContext, request.UserId.Value, cancellationToken)
            : await CartLookup.FindActiveByGuestAsync(dbContext, request.GuestSessionId!, cancellationToken);

        if (cart is null)
        {
            // No cart at all - removing a line from a cart that doesn't exist is still a no-op
            // success (idempotent DELETE semantics, api-contract.yaml). A decision branch worth
            // its own Stage tag: distinguishes "nothing to do" from an actual mutation below.
            logger.LogInformation(
                "Stage {Stage}: remove-cart-item no-op for sku {Sku} — no cart exists for this caller",
                "RemoveCartItemNoOpCartNotFound",
                request.Sku);
            return Result.Success();
        }

        if (request.IfMatchVersion is { } expectedVersion && cart.Version != expectedVersion)
        {
            logger.LogWarning(
                "Stage {Stage}: remove-cart-item rejected for cart {CartId}, sku {Sku} — version conflict (expected {ExpectedVersion}, actual {ActualVersion})",
                "CartVersionConflict",
                cart.CartId,
                request.Sku,
                expectedVersion,
                cart.Version);
            return Result.Failure(Error.Custom("version_conflict", "The cart has changed since it was last read; retry after a fresh GET."));
        }

        var now = dateTimeProvider.UtcNow;
        cart.RemoveItem(request.Sku, now, request.ActingPrincipalId);

        await CartMutationCompleter.CompleteAsync(dbContext, cache, cart, now, request.ActingPrincipalId, cancellationToken, logger);

        logger.LogInformation(
            "Stage {Stage}: remove-cart-item step of NormalShoppingPurchaseJourney completed for cart {CartId}, sku {Sku}",
            "RemoveCartItemStepCompleted",
            cart.CartId,
            request.Sku);

        return Result.Success();
    }
}
