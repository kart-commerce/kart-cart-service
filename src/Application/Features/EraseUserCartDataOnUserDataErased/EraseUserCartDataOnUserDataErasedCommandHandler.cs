using Kart.Cart.Application.Common.Interfaces;
using Kart.Shared.Auditing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kart.Cart.Application.Features.EraseUserCartDataOnUserDataErased;

public sealed class EraseUserCartDataOnUserDataErasedCommandHandler(
    ICartDbContext dbContext,
    ICartCacheService cache,
    ICartReadModelRepository readModel,
    IAuditLogWriter auditLogWriter)
    : IRequestHandler<EraseUserCartDataOnUserDataErasedCommand>
{
    public async Task Handle(EraseUserCartDataOnUserDataErasedCommand request, CancellationToken cancellationToken)
    {
        // idx_carts_user_id (database-design.md) - deliberately not status-scoped, unlike the
        // two partial active-only indexes, since erasure must reach a retained CheckedOut row too.
        var ownedCarts = await dbContext.Carts
            .Where(c => c.UserId == request.UserId)
            .ToListAsync(cancellationToken);

        var ownerKey = $"user:{request.UserId}";

        if (ownedCarts.Count == 0)
        {
            // Already erased (or never had a cart) - idempotent no-op, but still ensure the
            // cache/read-model entries are gone in case an earlier delivery partially applied.
            await cache.RemoveAsync(ownerKey, cancellationToken);
            await readModel.DeleteByOwnerKeyAsync(ownerKey, cancellationToken);
            return;
        }

        dbContext.Carts.RemoveRange(ownedCarts);
        await dbContext.SaveChangesAsync(cancellationToken);

        await cache.RemoveAsync(ownerKey, cancellationToken);
        await readModel.DeleteByOwnerKeyAsync(ownerKey, cancellationToken);

        await auditLogWriter.WriteAsync(AuditLogEntry.Create(
            serviceName: "kart-cart-service",
            actorId: "system:user-service-erasure-consumer",
            actorType: "system",
            action: "cart.erased",
            entityType: "Cart",
            entityId: request.UserId.ToString(),
            metadata: new Dictionary<string, object?> { ["cartCount"] = ownedCarts.Count }), cancellationToken);
    }
}
