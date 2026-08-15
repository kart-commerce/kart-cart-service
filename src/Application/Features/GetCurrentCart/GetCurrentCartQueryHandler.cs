using Kart.Cart.Application.Common;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Application.Common.Models;
using Kart.Shared.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.GetCurrentCart;

/// <summary>
/// Read path: Redis cache-aside -&gt; MongoDB read model -&gt; PostgreSQL (cold-start/projection-lag
/// fallback only) -&gt; a synthesized empty cart (database-design.md's amended Cache/MongoDB Read
/// Model sections). api-contract.yaml: "Returns 200 with an empty items array if the caller has
/// no persisted cart yet... this is not a 404 condition."
/// </summary>
public sealed class GetCurrentCartQueryHandler(
    ICartCacheService cache,
    ICartReadModelRepository readModel,
    ICartDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    ILogger<GetCurrentCartQueryHandler> logger)
    : IRequestHandler<GetCurrentCartQuery, Result<CartResponse>>
{
    public async Task<Result<CartResponse>> Handle(GetCurrentCartQuery request, CancellationToken cancellationToken)
    {
        var ownerKey = request.UserId is not null ? $"user:{request.UserId}" : $"guest:{request.GuestSessionId}";
        var ownerType = request.UserId is not null ? "User" : "Guest";

        var cached = await cache.GetAsync(ownerKey, cancellationToken);
        if (cached is not null)
        {
            // Decision branch: which of the three read layers actually served this request
            // (database-design.md's cache-aside -> read model -> write-model fallback chain).
            logger.LogInformation("Stage {Stage}: cart for {OwnerKey} served from Redis cache", "GetCartServedFromCache", ownerKey);
            logger.LogInformation("Stage {Stage}: get-cart step of NormalShoppingPurchaseJourney completed for {OwnerKey}", "GetCartStepCompleted", ownerKey);
            return Result.Success(cached);
        }

        var projected = await readModel.GetByOwnerKeyAsync(ownerKey, cancellationToken);
        if (projected is not null)
        {
            logger.LogInformation("Stage {Stage}: cart for {OwnerKey} served from MongoDB read model", "GetCartServedFromReadModel", ownerKey);
            await cache.SetAsync(projected, cancellationToken);
            logger.LogInformation("Stage {Stage}: get-cart step of NormalShoppingPurchaseJourney completed for {OwnerKey}", "GetCartStepCompleted", ownerKey);
            return Result.Success(projected);
        }

        // Cold-start/projection-lag fallback: the read side hasn't caught up yet (or never will,
        // if this owner truly has no cart) - PostgreSQL is always authoritative, so fall back to
        // it directly rather than surfacing a false "empty cart" while a write is still in flight.
        var writeModelCart = request.UserId is not null
            ? await CartLookup.FindActiveByUserAsync(dbContext, request.UserId.Value, cancellationToken)
            : await CartLookup.FindActiveByGuestAsync(dbContext, request.GuestSessionId!, cancellationToken);

        if (writeModelCart is not null)
        {
            logger.LogInformation(
                "Stage {Stage}: cart {CartId} for {OwnerKey} served from PostgreSQL write-model fallback (cache/read-model miss)",
                "GetCartServedFromWriteModelFallback",
                writeModelCart.CartId,
                ownerKey);
            var response = CartMapper.ToResponse(writeModelCart);
            await cache.SetAsync(response, cancellationToken);
            logger.LogInformation("Stage {Stage}: get-cart step of NormalShoppingPurchaseJourney completed for {OwnerKey}", "GetCartStepCompleted", ownerKey);
            return Result.Success(response);
        }

        logger.LogInformation("Stage {Stage}: no cart exists anywhere for {OwnerKey} — synthesized empty cart returned", "GetCartSynthesizedEmpty", ownerKey);
        logger.LogInformation("Stage {Stage}: get-cart step of NormalShoppingPurchaseJourney completed for {OwnerKey}", "GetCartStepCompleted", ownerKey);

        return Result.Success(new CartResponse(
            CartId: Guid.Empty,
            OwnerKey: ownerKey,
            OwnerType: ownerType,
            Status: "Active",
            Version: 0,
            Items: Array.Empty<CartLineItemResponse>(),
            LastUpdatedAt: dateTimeProvider.UtcNow));
    }
}
