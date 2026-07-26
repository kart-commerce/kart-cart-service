using Kart.Shared.Domain;

namespace Kart.Cart.Domain.Entities;

/// <summary>
/// Standard platform Outbox row (BRD §11; database-design.md's <c>cart_outbox_events</c>) —
/// inherits <see cref="OutboxEventBase"/> (Kart.Shared.Domain) rather than re-declaring
/// Id/AggregateId/EventType/Payload/OccurredAt/PublishedAt locally (kart-user-service precedent).
///
/// Carries two independent completion markers because this table serves two independent
/// consumers: <see cref="PublishedAt"/> (inherited) is set once
/// <c>Infrastructure/Messaging/OutboxRelayHostedService</c> has relayed the row onto RabbitMQ for
/// this service's one externally-documented published event (<c>CartCheckedOut</c>);
/// <see cref="ProjectedAt"/> is set once
/// <c>Infrastructure/Messaging/ReadModelProjectionHostedService</c> has folded the row into the
/// <c>cart_read_model</c> MongoDB projection (database-design.md's amendment). A row whose
/// <see cref="EventType"/> is <see cref="CartMutated"/> — the internal-only marker written for
/// every mutation that is not itself <c>CartCheckedOut</c> (add/set/remove item, merge, the
/// InventoryReservationFailed availability flag) — is still eligible for projection, just never
/// externally relayed (event-contract.md names only <c>CartCheckedOut</c> as a published event).
/// </summary>
public sealed class OutboxEvent : OutboxEventBase
{
    /// <summary>Internal-only marker event type: never externally published (not part of
    /// event-contract.md's Published Events table), but still projected into the read model —
    /// mirrors kart-user-service's <c>UserReadModelProjectionRequested</c>.</summary>
    public const string CartMutated = "CartMutated";

    public Guid CartId { get; private set; }
    public DateTimeOffset? ProjectedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }
    public string UpdatedBy { get; private set; } = "system:cart-outbox-relay";

    private OutboxEvent()
    {
    }

    public static OutboxEvent Create(Guid cartId, string eventType, string payloadJson, DateTimeOffset now, string createdBy) =>
        new(Guid.NewGuid(), cartId, eventType, payloadJson, now)
        {
            CartId = cartId,
            CreatedBy = createdBy,
            UpdatedAt = now
        };

    private OutboxEvent(Guid id, Guid aggregateId, string eventType, string payload, DateTimeOffset occurredAt)
        : base(id, aggregateId, eventType, payload, occurredAt)
    {
    }

    public void MarkProjected(DateTimeOffset projectedAt)
    {
        ProjectedAt = projectedAt;
        UpdatedAt = projectedAt;
        UpdatedBy = "system:cart-read-model-projector";
    }

    public new void MarkPublished(DateTimeOffset publishedAt)
    {
        base.MarkPublished(publishedAt);
        UpdatedAt = publishedAt;
        UpdatedBy = "system:cart-outbox-relay";
    }
}
