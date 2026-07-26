using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.RemoveCartItem;

public sealed class RemoveCartItemCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider)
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
            // success (idempotent DELETE semantics, api-contract.yaml).
            return Result.Success();
        }

        if (request.IfMatchVersion is { } expectedVersion && cart.Version != expectedVersion)
        {
            return Result.Failure(Error.Custom("version_conflict", "The cart has changed since it was last read; retry after a fresh GET."));
        }

        var now = dateTimeProvider.UtcNow;
        cart.RemoveItem(request.Sku, now, request.ActingPrincipalId);

        await CartMutationCompleter.CompleteAsync(dbContext, cache, cart, now, request.ActingPrincipalId, cancellationToken);
        return Result.Success();
    }
}
