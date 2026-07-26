using System.Collections.Concurrent;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;

namespace Kart.Cart.IntegrationTests.TestSupport;

/// <summary>
/// Test double for <see cref="ICartCacheService"/> — no real Redis instance in this test
/// environment (kart-user-service's own IntegrationTests take the equivalent approach of
/// swapping every external I/O dependency for an in-process substitute; this is that substitute
/// for Redis, the one piece with no lightweight embedded/in-memory equivalent package).
/// </summary>
public sealed class InMemoryCartCacheService : ICartCacheService
{
    private readonly ConcurrentDictionary<string, CartResponse> _entries = new();

    public Task<CartResponse?> GetAsync(string ownerKey, CancellationToken cancellationToken) =>
        Task.FromResult(_entries.TryGetValue(ownerKey, out var value) ? value : null);

    public Task SetAsync(CartResponse cart, CancellationToken cancellationToken)
    {
        _entries[cart.OwnerKey] = cart;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string ownerKey, CancellationToken cancellationToken)
    {
        _entries.TryRemove(ownerKey, out _);
        return Task.CompletedTask;
    }
}
