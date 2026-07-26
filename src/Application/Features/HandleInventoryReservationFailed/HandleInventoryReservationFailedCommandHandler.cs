using System.Text.Json;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kart.Cart.Application.Features.HandleInventoryReservationFailed;

public sealed class HandleInventoryReservationFailedCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    IDateTimeProvider dateTimeProvider)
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

        foreach (var cart in affectedCarts)
        {
            await cache.SetAsync(CartMapper.ToResponse(cart), cancellationToken);
        }
    }
}
