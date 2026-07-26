namespace Kart.Cart.Domain.Enums;

/// <summary>ddd-model.md value object. <see cref="CheckedOut"/> is terminal (invariant 4) —
/// no further direct mutation, merge, or InventoryReservationFailed-driven availability change
/// applies to a cart once it has checked out.</summary>
public enum CartStatus
{
    Active,
    CheckedOut
}
