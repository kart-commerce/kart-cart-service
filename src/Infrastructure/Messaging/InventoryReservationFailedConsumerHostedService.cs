using System.Text.Json;
using System.Text.Json.Serialization;
using Kart.Cart.Application.Features.HandleInventoryReservationFailed;
using Kart.Shared.Messaging;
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

    protected override string QueueName => "cart.inventory-reservation-failed.queue";

    protected override async Task ProcessAsync(ReadOnlyMemory<byte> body, IServiceProvider scopedProvider, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<InventoryReservationFailedPayload>(body.Span, SerializerOptions)
            ?? throw new InvalidOperationException("InventoryReservationFailed payload deserialized to null.");

        var sender = scopedProvider.GetRequiredService<ISender>();
        await sender.Send(new HandleInventoryReservationFailedCommand(payload.Sku), cancellationToken);
    }

    private sealed record InventoryReservationFailedPayload(
        [property: JsonPropertyName("orderId")] string? OrderId,
        [property: JsonPropertyName("sku")] string Sku);
}
