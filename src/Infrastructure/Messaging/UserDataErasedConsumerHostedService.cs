using System.Text.Json;
using System.Text.Json.Serialization;
using Kart.Cart.Application.Features.EraseUserCartDataOnUserDataErased;
using Kart.Shared.Messaging;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Kart.Cart.Infrastructure.Messaging;

/// <summary>Consumes User Service's <c>UserDataErased</c> (<c>user.exchange</c> /
/// <c>user.data-erased</c>) — CART-8's trigger (ADR-0016, updated to name Cart directly).
/// Compliance-critical tier: 5x retry, exponential backoff, on-call paging on DLQ exhaustion.</summary>
public sealed class UserDataErasedConsumerHostedService(
    IConnectionFactory connectionFactory,
    MessageBusManifest manifest,
    IServiceScopeFactory scopeFactory,
    ILogger<UserDataErasedConsumerHostedService> logger)
    : RabbitMqConsumerHostedServiceBase(connectionFactory, manifest, scopeFactory, logger, "x-cart-service-retry-count")
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    protected override string QueueName => "cart.user-data-erased.queue";

    protected override async Task ProcessAsync(ReadOnlyMemory<byte> body, IServiceProvider scopedProvider, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<UserDataErasedPayload>(body.Span, SerializerOptions)
            ?? throw new InvalidOperationException("UserDataErased payload deserialized to null.");

        if (!Guid.TryParse(payload.UserId, out var userId))
        {
            throw new InvalidOperationException($"UserDataErased payload carried a non-GUID userId '{payload.UserId}'.");
        }

        var sender = scopedProvider.GetRequiredService<ISender>();
        await sender.Send(new EraseUserCartDataOnUserDataErasedCommand(userId), cancellationToken);
    }

    private sealed record UserDataErasedPayload(
        [property: JsonPropertyName("userId")] string UserId,
        [property: JsonPropertyName("erasedAt")] DateTimeOffset ErasedAt);
}
