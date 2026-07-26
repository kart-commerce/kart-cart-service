using Kart.Cart.Application.Common.Interfaces;
using KartInventoryService.Api.Grpc;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
// The enclosing namespace below ends in ".Grpc", which shadows the top-level "Grpc" namespace
// for unqualified references written inside it - an alias resolved here, before the namespace
// declaration, is unaffected by that shadowing.
using GrpcRpcException = Grpc.Core.RpcException;

namespace Kart.Cart.Infrastructure.Grpc;

/// <summary>
/// design-decisions.md's "Resilience Pattern for Checkout-Time Stock/Price Validation": a
/// synchronous gRPC call to kart-inventory-service's <c>InventoryAvailabilityService.CheckAvailability</c>,
/// wrapped in a timeout and a circuit breaker that both fail OPEN (return "sufficient") rather
/// than block or fail checkout — this call is a UX improvement (surface unavailability earlier),
/// never a gate, since Inventory alone enforces the oversell invariant at reservation time.
/// Registered as a singleton so the circuit breaker's open/closed state is shared across requests
/// (a per-request instance would never actually trip).
/// </summary>
public sealed class StockValidationClient : IStockValidationClient, IDisposable
{
    private readonly GrpcChannel _channel;
    private readonly InventoryAvailabilityService.InventoryAvailabilityServiceClient _client;
    private readonly IAsyncPolicy _resiliencePolicy;
    private readonly ILogger<StockValidationClient> _logger;

    public StockValidationClient(IOptions<GrpcOptions> options, ILogger<StockValidationClient> logger)
    {
        _logger = logger;
        _channel = GrpcChannel.ForAddress(options.Value.InventoryServiceAddress);
        _client = new InventoryAvailabilityService.InventoryAvailabilityServiceClient(_channel);

        var timeoutPolicy = Policy.TimeoutAsync(TimeSpan.FromMilliseconds(options.Value.TimeoutMilliseconds), TimeoutStrategy.Optimistic);
        var circuitBreakerPolicy = Policy
            .Handle<Exception>()
            .CircuitBreakerAsync(
                exceptionsAllowedBeforeBreaking: 5,
                durationOfBreak: TimeSpan.FromSeconds(30),
                onBreak: (ex, breakDelay) => logger.LogWarning(ex, "Inventory stock-validation circuit opened for {BreakDelay}; checkout will fail open until it resets.", breakDelay),
                onReset: () => logger.LogInformation("Inventory stock-validation circuit reset."));

        _resiliencePolicy = Policy.WrapAsync(circuitBreakerPolicy, timeoutPolicy);
    }

    public async Task<bool> IsSufficientAsync(string sku, int requestedQuantity, CancellationToken cancellationToken)
    {
        try
        {
            return await _resiliencePolicy.ExecuteAsync(
                async ct =>
                {
                    var response = await _client.CheckAvailabilityAsync(
                        new CheckAvailabilityRequest { Sku = sku, RequestedQty = requestedQuantity },
                        deadline: DateTime.UtcNow.AddSeconds(5),
                        cancellationToken: ct);
                    return response.Sufficient;
                },
                cancellationToken);
        }
        catch (Exception ex) when (ex is TimeoutRejectedException or BrokenCircuitException or GrpcRpcException)
        {
            _logger.LogWarning(ex, "Checkout-time stock validation for {Sku} failed (timeout/circuit-open/transport error); failing open.", sku);
            return true;
        }
    }

    public void Dispose() => _channel.Dispose();
}
