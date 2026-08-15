using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Mapping;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Shared.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Infrastructure.Messaging;

/// <summary>
/// The CQRS read-side projector (database-design.md's amendment): an in-process poller (no
/// RabbitMQ hop) reading unprojected <c>cart_outbox_events</c> rows and rebuilding the
/// corresponding <c>cart_read_model</c> MongoDB document from the <i>current</i> PostgreSQL
/// write-model state — never from the outbox row's own payload, so the read model is literally
/// rebuildable from the write model, not just true-by-construction of the payload. Acts on every
/// outbox row regardless of <c>EventType</c>, including the internal
/// <see cref="Domain.Entities.OutboxEvent.CartMutated"/> marker — this is why projection tracks
/// its own independent <c>projected_at</c> completion marker rather than reusing
/// <c>published_at</c> (kart-user-service precedent).
/// </summary>
public sealed class ReadModelProjectionHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<ReadModelProjectionHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private const int BatchSize = 50;

    // Every outbox row this projector ever sees originates from this service's own participation
    // in the shopping journey (see OutboxRelayHostedService's identical comment) — safe to push
    // unconditionally rather than deriving it per-row from CreatedBy.
    private const string ShoppingJourneyFlowName = "NormalShoppingPurchaseJourney";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProjectPendingBatchAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cart read-model projection cycle failed; will retry next poll.");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task ProjectPendingBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CartDbContext>();
        var readModel = scope.ServiceProvider.GetRequiredService<ICartReadModelRepository>();

        // Ordered client-side — see OutboxRelayHostedService's identical comment: the
        // unprojected set is always small, and SQLite (this repo's own integration tests) cannot
        // translate ORDER BY over DateTimeOffset server-side.
        var pending = (await dbContext.OutboxEvents
                .Where(e => e.ProjectedAt == null)
                .ToListAsync(cancellationToken))
            .OrderBy(e => e.OccurredAt)
            .Take(BatchSize)
            .ToList();

        if (pending.Count == 0)
        {
            return;
        }

        using var _ = KartFlowContext.Push(ShoppingJourneyFlowName);

        var now = DateTimeOffset.UtcNow;
        foreach (var cartId in pending.Select(e => e.CartId).Distinct())
        {
            // Checkpoint-logging taxonomy stage 11: CQRS denormalized-read-model write.
            logger.LogInformation("Stage {Stage}: read-model write started for cart {CartId}", "CartReadModelWriteStarted", cartId);

            var cart = await dbContext.Carts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.CartId == cartId, cancellationToken);

            if (cart is null)
            {
                // The cart was deleted since this outbox row was written (erasure or soft-expiry
                // purge, both of which already explicitly delete their own read-model
                // document/cache entry) — nothing further to project for it.
                logger.LogInformation(
                    "Stage {Stage}: read-model write skipped for cart {CartId} — cart no longer exists (erased or purged)",
                    "CartReadModelWriteSkippedCartGone",
                    cartId);
                continue;
            }

            await readModel.UpsertAsync(CartMapper.ToResponse(cart), cancellationToken);

            logger.LogInformation("Stage {Stage}: read model persisted for cart {CartId}", "CartReadModelPersisted", cartId);
        }

        foreach (var outboxEvent in pending)
        {
            outboxEvent.MarkProjected(now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
