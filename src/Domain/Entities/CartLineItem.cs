using Kart.Cart.Domain.Enums;

namespace Kart.Cart.Domain.Entities;

/// <summary>
/// Child entity of the <see cref="Cart"/> aggregate (ddd-model.md) — identified by
/// <see cref="Sku"/> *within its parent cart*, not a globally unique id (Modeling Decision #3:
/// invariant 3 already forbids more than one line per Sku within a cart, so Sku is a sufficient
/// stable identity key inside the aggregate boundary).
/// </summary>
public sealed class CartLineItem
{
    public Guid LineItemId { get; private set; }
    public Guid CartId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public LineItemAvailability Availability { get; private set; } = LineItemAvailability.Available;

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public string UpdatedBy { get; private set; } = string.Empty;

    private CartLineItem()
    {
    }

    internal static CartLineItem Create(Guid cartId, string sku, int quantity, DateTimeOffset now, string actor) => new()
    {
        LineItemId = Guid.NewGuid(),
        CartId = cartId,
        Sku = sku,
        Quantity = quantity,
        Availability = LineItemAvailability.Available,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
        UpdatedBy = actor
    };

    internal void IncrementQuantity(int by, DateTimeOffset now, string actor)
    {
        Quantity += by;
        UpdatedAt = now;
        UpdatedBy = actor;
    }

    internal void SetQuantity(int quantity, DateTimeOffset now, string actor)
    {
        Quantity = quantity;
        UpdatedAt = now;
        UpdatedBy = actor;
    }

    /// <summary>requirement-spec Decision D3: set only by consuming InventoryReservationFailed
    /// pre-checkout. No-op if already flagged (idempotent-by-construction, design-decisions.md's
    /// "Reliable Event Publication and Idempotent Event Consumption" decision).</summary>
    internal bool FlagUnavailable(DateTimeOffset now)
    {
        if (Availability == LineItemAvailability.FlaggedUnavailable)
        {
            return false;
        }

        Availability = LineItemAvailability.FlaggedUnavailable;
        UpdatedAt = now;
        UpdatedBy = "system:inventory-reservation-failed-consumer";
        return true;
    }

    /// <summary>Cleared on the line item's next successful checkout-time validation
    /// (ddd-model.md's LineItemAvailability doc comment).</summary>
    internal bool ClearAvailabilityFlag(DateTimeOffset now, string actor)
    {
        if (Availability == LineItemAvailability.Available)
        {
            return false;
        }

        Availability = LineItemAvailability.Available;
        UpdatedAt = now;
        UpdatedBy = actor;
        return true;
    }
}
