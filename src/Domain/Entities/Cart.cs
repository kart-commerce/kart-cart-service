using Kart.Cart.Domain.Enums;
using Kart.Shared.Domain;

namespace Kart.Cart.Domain.Entities;

/// <summary>
/// Aggregate root (ddd-model.md) — identified by <see cref="CartId"/>. Per requirement-spec.md
/// §1, Cart stands alone as its own bounded context; per ddd-model.md, this is the *only*
/// aggregate root this service owns.
///
/// <c>CartOwner</c> (ddd-model.md value object) is modeled directly as two mutually exclusive
/// nullable properties (<see cref="UserId"/> XOR <see cref="GuestSessionId"/>) rather than a
/// nested owned type, matching database-design.md's <c>carts</c> table shape (a CHECK constraint
/// over two plain columns, not a JSON/owned sub-document) — invariant 1 is enforced in the two
/// factory methods below, the only places a Cart comes into existence.
///
/// Business-rule outcomes a caller already anticipates (the 100-line-item cap, checkout on an
/// empty cart) are surfaced as <see cref="Result"/>/<see cref="Result{T}"/>
/// (<c>Kart.Shared.Domain</c>), per kart-conventions.md's Error Handling section — exceptions
/// are reserved for genuine infrastructure failures, never an expected domain outcome.
/// </summary>
public sealed class Cart
{
    /// <summary>requirement-spec Decision D4 / ddd-model.md invariant 2.</summary>
    public const int MaxLineItems = 100;

    private readonly List<CartLineItem> _items = new();

    public Guid CartId { get; private set; }
    public Guid? UserId { get; private set; }
    public string? GuestSessionId { get; private set; }
    public CartStatus Status { get; private set; } = CartStatus.Active;
    public long Version { get; private set; } = 1;

    public IReadOnlyCollection<CartLineItem> Items => _items.AsReadOnly();

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public string UpdatedBy { get; private set; } = string.Empty;

    public CartOwnerType OwnerType => UserId is not null ? CartOwnerType.User : CartOwnerType.Guest;

    /// <summary>The <c>ownerKey</c> used for the Redis cache key and the MongoDB read model's
    /// shard key (database-design.md) — <c>user:{userId}</c> or <c>guest:{guestSessionId}</c>.</summary>
    public string OwnerKey => UserId is not null ? $"user:{UserId}" : $"guest:{GuestSessionId}";

    private Cart()
    {
    }

    public static Cart CreateForUser(Guid userId, DateTimeOffset now, string actor) => new()
    {
        CartId = Guid.NewGuid(),
        UserId = userId,
        GuestSessionId = null,
        Status = CartStatus.Active,
        Version = 1,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
        UpdatedBy = actor
    };

    public static Cart CreateForGuest(string guestSessionId, DateTimeOffset now, string actor) => new()
    {
        CartId = Guid.NewGuid(),
        UserId = null,
        GuestSessionId = guestSessionId,
        Status = CartStatus.Active,
        Version = 1,
        CreatedAt = now,
        UpdatedAt = now,
        CreatedBy = actor,
        UpdatedBy = actor
    };

    /// <summary>Additive: an existing line for <paramref name="sku"/> has <paramref name="quantity"/>
    /// added onto it (invariant 3); a new line is created if <paramref name="sku"/> is not yet
    /// present, subject to the 100-distinct-line-item cap (invariant 2, Decision D4).</summary>
    public Result AddOrIncrementItem(string sku, int quantity, DateTimeOffset now, string actor)
    {
        if (Status == CartStatus.CheckedOut)
        {
            return Result.Failure(Error.Conflict("Cart has already checked out."));
        }

        var existing = _items.FirstOrDefault(i => i.Sku == sku);
        if (existing is not null)
        {
            existing.IncrementQuantity(quantity, now, actor);
        }
        else
        {
            if (_items.Count >= MaxLineItems)
            {
                return Result.Failure(Error.Custom(
                    "cart_line_item_limit_exceeded",
                    $"Cart already holds the maximum of {MaxLineItems} distinct line items."));
            }

            _items.Add(CartLineItem.Create(CartId, sku, quantity, now, actor));
        }

        Touch(now, actor);
        return Result.Success();
    }

    /// <summary>Idempotent set (not additive): replaces the line's quantity to an exact value,
    /// creating the line if absent (api-contract.yaml's <c>PUT /v1/cart/items/{sku}</c>).</summary>
    public Result SetItemQuantity(string sku, int quantity, DateTimeOffset now, string actor)
    {
        if (Status == CartStatus.CheckedOut)
        {
            return Result.Failure(Error.Conflict("Cart has already checked out."));
        }

        var existing = _items.FirstOrDefault(i => i.Sku == sku);
        if (existing is not null)
        {
            existing.SetQuantity(quantity, now, actor);
        }
        else
        {
            if (_items.Count >= MaxLineItems)
            {
                return Result.Failure(Error.Custom(
                    "cart_line_item_limit_exceeded",
                    $"Cart already holds the maximum of {MaxLineItems} distinct line items."));
            }

            _items.Add(CartLineItem.Create(CartId, sku, quantity, now, actor));
        }

        Touch(now, actor);
        return Result.Success();
    }

    /// <summary>Idempotent by standard REST DELETE semantics: a no-op if <paramref name="sku"/>
    /// was already absent (api-contract.yaml).</summary>
    public void RemoveItem(string sku, DateTimeOffset now, string actor)
    {
        var existing = _items.FirstOrDefault(i => i.Sku == sku);
        if (existing is null)
        {
            return;
        }

        _items.Remove(existing);
        Touch(now, actor);
    }

    /// <summary>
    /// requirement-spec Decision D2 / ddd-model.md Modeling Decision #1: sum quantities for SKUs
    /// present in both carts, keep (union) SKUs present in only one, cap the result at
    /// <see cref="MaxLineItems"/> by dropping the lowest-quantity overflow lines (Cart never
    /// models price — ddd-model.md's Cross-Aggregate Interaction section — so quantity is the
    /// only signal available to rank "lowest value" by). This never fails/returns a
    /// <see cref="Result"/>: merge is designed to always succeed (edge-cases.md "Guest-to-user
    /// cart merge conflict").
    /// </summary>
    public void MergeGuestCart(Cart guestCart, DateTimeOffset now, string actor)
    {
        if (Status == CartStatus.CheckedOut)
        {
            return;
        }

        foreach (var guestItem in guestCart.Items)
        {
            var existing = _items.FirstOrDefault(i => i.Sku == guestItem.Sku);
            if (existing is not null)
            {
                existing.IncrementQuantity(guestItem.Quantity, now, actor);
            }
            else
            {
                _items.Add(CartLineItem.Create(CartId, guestItem.Sku, guestItem.Quantity, now, actor));
            }
        }

        if (_items.Count > MaxLineItems)
        {
            var overflow = _items
                .OrderBy(i => i.Quantity)
                .Take(_items.Count - MaxLineItems)
                .ToList();

            foreach (var dropped in overflow)
            {
                _items.Remove(dropped);
            }
        }

        Touch(now, actor);
    }

    /// <summary>ddd-model.md invariant 4: transitions Active -> CheckedOut, terminal. Naturally
    /// idempotent — a repeat call on an already-CheckedOut cart is a no-op success
    /// (api-contract.yaml), never re-raising <c>CartCheckedOut</c>.</summary>
    public Result Checkout(DateTimeOffset now, string actor)
    {
        if (Status == CartStatus.CheckedOut)
        {
            return Result.Success();
        }

        if (_items.Count == 0)
        {
            return Result.Failure(Error.Custom("cart_empty", "Cannot check out an empty cart."));
        }

        Status = CartStatus.CheckedOut;
        Touch(now, actor);
        return Result.Success();
    }

    /// <summary>requirement-spec Decision D3: flags the matching line unavailable, only while
    /// still <see cref="CartStatus.Active"/> (ddd-model.md invariant 4) — a no-op otherwise,
    /// which is exactly what keeps this idempotent under checkout/event-ordering races
    /// (edge-cases.md "Checkout races InventoryReservationFailed").</summary>
    public void ApplyInventoryReservationFailed(string sku, DateTimeOffset now)
    {
        if (Status != CartStatus.Active)
        {
            return;
        }

        var item = _items.FirstOrDefault(i => i.Sku == sku);
        if (item is null)
        {
            return;
        }

        if (item.FlagUnavailable(now))
        {
            UpdatedAt = now;
            UpdatedBy = "system:inventory-reservation-failed-consumer";
        }
    }

    /// <summary>Cleared on a line item's next successful checkout-time stock/price validation
    /// (design-decisions.md's "Resilience Pattern for Checkout-Time Stock/Price Validation").</summary>
    public void ClearAvailabilityFlag(string sku, DateTimeOffset now, string actor)
    {
        var item = _items.FirstOrDefault(i => i.Sku == sku);
        if (item is not null && item.ClearAvailabilityFlag(now, actor))
        {
            UpdatedAt = now;
            UpdatedBy = actor;
        }
    }

    private void Touch(DateTimeOffset now, string actor)
    {
        Version++;
        UpdatedAt = now;
        UpdatedBy = actor;
    }
}
