using System.Text;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Shared.Messaging;
using Kart.Shared.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Kart.Cart.Infrastructure.Messaging;

/// <summary>
/// The Outbox poller/relay (BRD §11): reads unpublished <c>cart_outbox_events</c> rows and
/// publishes them to RabbitMQ, marking <c>published_at</c> only after the broker accepts them.
/// Rows whose <see cref="Domain.Entities.OutboxEvent.EventType"/> is the internal
/// <see cref="Domain.Entities.OutboxEvent.CartMutated"/> marker (not one of this service's
/// externally-documented published events) are marked published without an actual AMQP publish —
/// there is nothing external to relay for them; see <see cref="ReadModelProjectionHostedService"/>
/// for the independent poller that acts on every row regardless of type.
/// </summary>
public sealed class OutboxRelayHostedService(
    IConnectionFactory connectionFactory,
    MessageBusManifest manifest,
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxRelayHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(10);
    private const int BatchSize = 50;

    // Every row this relay ever sees originates from this service's own participation in the
    // shopping journey (CartMutated from add/set/remove/merge, or CartCheckedOut from checkout) —
    // no other flow writes to cart_outbox_events, so it's safe to push this unconditionally
    // rather than deriving it per-row (contrast kart-user-service's ReadModelProjectionHostedService,
    // which folds rows from more than one flow and must derive Flow from CreatedBy instead).
    private const string ShoppingJourneyFlowName = "NormalShoppingPurchaseJourney";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var connection = connectionFactory.CreateConnection();
                using var channel = connection.CreateModel();
                RabbitMqTopologyProvisioner.Declare(channel, manifest);
                await RunRelayLoopAsync(channel, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cart outbox relay lost its RabbitMQ connection; reconnecting in {Delay}.", ReconnectDelay);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    private async Task RunRelayLoopAsync(IModel channel, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await RelayPendingBatchAsync(channel, stoppingToken);
            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task RelayPendingBatchAsync(IModel channel, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CartDbContext>();

        // Ordered client-side, not via ORDER BY: the unpublished set is always small, and some
        // providers (SQLite, used in this repo's own integration tests) cannot translate ORDER BY
        // over DateTimeOffset server-side (kart-user-service precedent).
        var pending = (await dbContext.OutboxEvents
                .Where(e => e.PublishedAt == null)
                .ToListAsync(cancellationToken))
            .OrderBy(e => e.OccurredAt)
            .Take(BatchSize)
            .ToList();

        if (pending.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        using var _ = KartFlowContext.Push(ShoppingJourneyFlowName);

        foreach (var outboxEvent in pending)
        {
            if (!manifest.TryGetPublishedEvent(outboxEvent.EventType, out var published))
            {
                // Internal-only marker (CartMutated) — nothing to relay externally. Still a
                // meaningfully different code path from an actual publish below (decision branch),
                // worth its own Stage tag so "why didn't this event show up on RabbitMQ" is
                // answerable by a Loki search rather than reading source.
                outboxEvent.MarkPublished(now);
                logger.LogInformation(
                    "Stage {Stage}: outbox event {EventId} of type {EventType} marked published without an external relay (internal-only marker)",
                    "OutboxEventMarkerSkippedNoExternalPublish",
                    outboxEvent.Id,
                    outboxEvent.EventType);
                continue;
            }

            var properties = channel.CreateBasicProperties();
            properties.Persistent = true;
            properties.MessageId = outboxEvent.Id.ToString();
            properties.ContentType = "application/json";

            channel.BasicPublish(
                exchange: published.Exchange,
                routingKey: published.RoutingKey,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(outboxEvent.Payload));

            outboxEvent.MarkPublished(now);

            // Checkpoint-logging taxonomy stage 8: the outbox relay's poller, last line in the
            // producer — kart-identity-service's OutboxRelayHostedService precedent.
            logger.LogInformation(
                "Stage {Stage}: outbox event {EventId} of type {EventType} published to {Exchange}/{RoutingKey}",
                "OutboxEventPublished",
                outboxEvent.Id,
                outboxEvent.EventType,
                published.Exchange,
                published.RoutingKey);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
