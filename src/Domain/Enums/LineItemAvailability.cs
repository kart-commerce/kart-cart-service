namespace Kart.Cart.Domain.Enums;

/// <summary>ddd-model.md value object. Set to <see cref="FlaggedUnavailable"/> only by consuming
/// InventoryReservationFailed pre-checkout (requirement-spec Decision D3); cleared back to
/// <see cref="Available"/> on the line item's next successful checkout-time validation.</summary>
public enum LineItemAvailability
{
    Available,
    FlaggedUnavailable
}
