using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.AddCartItem;

public sealed class AddCartItemCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider)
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
            return Result.Failure<CartResponse>(Error.Custom("version_conflict", "The cart has changed since it was last read; retry after a fresh GET."));
        }

        var mutationResult = cart.AddOrIncrementItem(request.Sku, request.Quantity, now, request.ActingPrincipalId);
        if (mutationResult.IsFailure)
        {
            return Result.Failure<CartResponse>(mutationResult.Error);
        }

        if (isNewCart)
        {
            dbContext.Carts.Add(cart);
        }

        var response = await CartMutationCompleter.CompleteAsync(dbContext, cache, cart, now, request.ActingPrincipalId, cancellationToken);
        return Result.Success(response);
    }
}
