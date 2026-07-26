using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Application.Features.PurgeExpiredCarts;

public sealed class PurgeExpiredCartsCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    ICartReadModelRepository readModel,
    IDateTimeProvider dateTimeProvider,
    ILogger<PurgeExpiredCartsCommandHandler> logger)
    : IRequestHandler<PurgeExpiredCartsCommand, int>
{
    private static readonly TimeSpan UserSlidingWindowPlusGrace = TimeSpan.FromDays(60);
    private static readonly TimeSpan GuestSlidingWindowPlusGrace = TimeSpan.FromDays(37);

    public async Task<int> Handle(PurgeExpiredCartsCommand request, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNow;
        var userCutoff = now - UserSlidingWindowPlusGrace;
        var guestCutoff = now - GuestSlidingWindowPlusGrace;

        // idx_carts_active_updated_at (database-design.md) backs this scan with an index-only
        // lookup rather than a full-table scan.
        var expired = await dbContext.Carts
            .Where(c => c.Status == CartStatus.Active
                && ((c.UserId != null && c.UpdatedAt < userCutoff)
                    || (c.GuestSessionId != null && c.UpdatedAt < guestCutoff)))
            .ToListAsync(cancellationToken);

        if (expired.Count == 0)
        {
            return 0;
        }

        var ownerKeys = expired.Select(c => c.OwnerKey).ToList();

        dbContext.Carts.RemoveRange(expired);
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var ownerKey in ownerKeys)
        {
            await cache.RemoveAsync(ownerKey, cancellationToken);
            await readModel.DeleteByOwnerKeyAsync(ownerKey, cancellationToken);
        }

        logger.LogInformation("Soft-expiry purge removed {Count} abandoned cart(s).", expired.Count);
        return expired.Count;
    }
}
