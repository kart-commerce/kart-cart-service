using System.Text.Json;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.HandleInventoryReservationFailed;

public sealed class HandleInventoryReservationFailedCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider,
    ILogger<HandleInventoryReservationFailedCommandHandler> logger)
    : IRequestHandler<HandleInventoryReservationFailedCommand>
{
    public async Task Handle(HandleInventoryReservationFailedCommand request, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;

        var affectedCarts = await dbContext.Carts
            .Include(c => c.Items)
            .Where(c => c.Status == CartStatus.Active && c.Items.Any(i => i.Sku == request.Sku))
            .ToListAsync(cancellationToken);

        if (affectedCarts.Count == 0)
        {
            // Decision branch: no Active cart currently holds this sku — a legitimate no-op, not
            // a failure (the sku may have been checked out, removed, or never added by anyone).
            logger.LogInformation(
                "Stage {Stage}: no Active cart holds sku {Sku} — inventory-reservation-failed handling is a no-op",
                "InventoryReservationFailedNoOpNoAffectedCarts",
                request.Sku);
            return;
        }

        foreach (var cart in affectedCarts)
        {
            cart.ApplyInventoryReservationFailed(request.Sku, now);

            dbContext.OutboxEvents.Add(Domain.Entities.OutboxEvent.Create(
                cart.CartId,
                Domain.Entities.OutboxEvent.CartMutated,
                JsonSerializer.Serialize(new { cartId = cart.CartId }),
                now,
                "system:inventory-reservation-failed-consumer"));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Stage {Stage}: {CartCount} cart(s) persisted with sku {Sku} flagged unavailable, outbox events enqueued",
            "InventoryReservationFailedCartsPersistedOutboxEventsEnqueued",
            affectedCarts.Count,
            request.Sku);

        foreach (var cart in affectedCarts)
        {
            await cache.SetAsync(CartMapper.ToResponse(cart), cancellationToken);
        }

        logger.LogInformation(
            "Stage {Stage}: inventory-reservation-failed handling step of NormalShoppingPurchaseJourney completed for sku {Sku}",
            "HandleInventoryReservationFailedStepCompleted",
            request.Sku);
    }
}
