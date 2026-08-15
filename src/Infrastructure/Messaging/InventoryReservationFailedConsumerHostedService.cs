using System.Text.Json;
using System.Text.Json.Serialization;
using Kart.Cart.Application.Features.HandleInventoryReservationFailed;
using Kart.Shared.Messaging;
using Kart.Shared.Observability;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Kart.Cart.Infrastructure.Messaging;

/// <summary>Consumes Inventory's <c>InventoryReservationFailed</c> (<c>inventory.exchange</c> /
/// <c>inventory.reservation.failed</c>) — CART-7's trigger. Cart is a co-consumer alongside
/// Order (event-contract.md).</summary>
public sealed class InventoryReservationFailedConsumerHostedService(
    IConnectionFactory connectionFactory,
    MessageBusManifest manifest,
    IServiceScopeFactory scopeFactory,
    ILogger<InventoryReservationFailedConsumerHostedService> logger)
    : RabbitMqConsumerHostedServiceBase(connectionFactory, manifest, scopeFactory, logger, "x-cart-service-retry-count")
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    // This event flows back into the same shopping journey whose checkout step reads the
    // availability flag it sets here (CheckoutCartCommandHandler's ItemStockInsufficientAvailabilityFlagged
    // branch) — kart-order-service's own rollout-status entry lists this same flow for its
    // symmetric consumer.
    private const string ShoppingJourneyFlowName = "NormalShoppingPurchaseJourney";

    protected override string QueueName => "cart.inventory-reservation-failed.queue";

    protected override async Task ProcessAsync(ReadOnlyMemory<byte> body, IServiceProvider scopedProvider, CancellationToken cancellationToken)
    {
        using var flowScope = KartFlowContext.Push(ShoppingJourneyFlowName);

        var payload = JsonSerializer.Deserialize<InventoryReservationFailedPayload>(body.Span, SerializerOptions)
            ?? throw new InvalidOperationException("InventoryReservationFailed payload deserialized to null.");

        var logger = scopedProvider.GetRequiredService<ILogger<InventoryReservationFailedConsumerHostedService>>();

        // Checkpoint-logging taxonomy stage 9: consumer's entry point, first line in the
        // consuming service.
        logger.LogInformation(
            "Stage {Stage}: InventoryReservationFailed consumed from {Queue} for sku {Sku}",
            "InventoryReservationFailedConsumed",
            QueueName,
            payload.Sku);

        var sender = scopedProvider.GetRequiredService<ISender>();
        var command = new HandleInventoryReservationFailedCommand(payload.Sku);

        // Stage 10: the consumer dispatches its own internal command.
        logger.LogInformation(
            "Stage {Stage}: HandleInventoryReservationFailedCommand dispatched for sku {Sku}",
            "HandleInventoryReservationFailedCommandDispatched",
            payload.Sku);

        await sender.Send(command, cancellationToken);
    }

    private sealed record InventoryReservationFailedPayload(
        [property: JsonPropertyName("orderId")] string? OrderId,
        [property: JsonPropertyName("sku")] string Sku);
}
