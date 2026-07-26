using System.Collections.Concurrent;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;

namespace Kart.Cart.IntegrationTests.TestSupport;

/// <summary>Test double for <see cref="ICartReadModelRepository"/> — no real MongoDB instance in
/// this test environment; the HTTP-pipeline tests exercise the write side and the Redis
/// cache-aside path directly, so this only needs to behave correctly for the cold-start/erasure
/// code paths that touch it.</summary>
public sealed class InMemoryCartReadModelRepository : ICartReadModelRepository
{
    private readonly ConcurrentDictionary<Guid, CartResponse> _documents = new();

    public Task<CartResponse?> GetByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken) =>
        Task.FromResult(_documents.Values.FirstOrDefault(d => d.OwnerKey == ownerKey && d.Status == "Active"));

    public Task UpsertAsync(CartResponse cart, CancellationToken cancellationToken)
    {
        _documents[cart.CartId] = cart;
        return Task.CompletedTask;
    }

    public Task DeleteByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken)
    {
        foreach (var key in _documents.Where(kv => kv.Value.OwnerKey == ownerKey).Select(kv => kv.Key).ToList())
        {
            _documents.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }
}
