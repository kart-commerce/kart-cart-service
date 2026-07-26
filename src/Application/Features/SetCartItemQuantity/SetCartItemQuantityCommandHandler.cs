using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;

namespace Kart.Cart.Application.Features.SetCartItemQuantity;

public sealed class SetCartItemQuantityCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<SetCartItemQuantityCommand, Result<CartResponse>>
{
    public async Task<Result<CartResponse>> Handle(SetCartItemQuantityCommand request, CancellationToken cancellationToken)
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

        var mutationResult = cart.SetItemQuantity(request.Sku, request.Quantity, now, request.ActingPrincipalId);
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
