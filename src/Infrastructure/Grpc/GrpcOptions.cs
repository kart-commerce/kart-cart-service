namespace Kart.Cart.Infrastructure.Grpc;

public sealed class GrpcOptions
{
    public const string SectionName = "Grpc";

    /// <summary>kart-inventory-service's gRPC endpoint (its own
    /// <c>InventoryAvailabilityService</c>, <c>kart.inventory.v1</c> package).</summary>
    public string InventoryServiceAddress { get; set; } = "http://localhost:6001";

    /// <summary>design-decisions.md: "wrapped in a timeout scoped inside Cart's own latency
    /// budget" (P95 &lt; 150ms overall) - kept well inside that so a slow Inventory never eats
    /// the whole checkout budget.</summary>
    public int TimeoutMilliseconds { get; set; } = 300;
}
