namespace Kart.Cart.Application.Common.Interfaces;

/// <summary>
/// design-decisions.md's "Resilience Pattern for Checkout-Time Stock/Price Validation" — a
/// synchronous, timeout-guarded, circuit-breaker-wrapped gRPC call to
/// <c>kart-inventory-service</c>'s <c>InventoryAvailabilityService.CheckAvailability</c>. This is
/// a UX improvement (surface unavailability earlier), never a gate: Inventory alone enforces the
/// oversell invariant at reservation time (ddd-model.md), so every implementation of this
/// interface must fail open (return <c>true</c>) on timeout/circuit-open/any transport error,
/// never block or fail checkout.
/// </summary>
public interface IStockValidationClient
{
    Task<bool> IsSufficientAsync(string sku, int requestedQuantity, CancellationToken cancellationToken);
}
