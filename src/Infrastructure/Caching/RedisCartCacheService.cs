using System.Text.Json;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using StackExchange.Redis;

namespace Kart.Cart.Infrastructure.Caching;

/// <summary>
/// database-design.md's amended "Cache (Redis)" section — cache-aside in front of the MongoDB
/// read model, key <c>cart:{ownerKey}</c>. Sliding TTL: 30 days idle for a <c>user:*</c> owner,
/// 7 days idle for a <c>guest:*</c> owner (requirement-spec Decision D1), reset on every read or
/// write by re-issuing the same TTL on every <see cref="GetAsync"/>/<see cref="SetAsync"/> call.
/// </summary>
public sealed class RedisCartCacheService(IConnectionMultiplexer connectionMultiplexer) : ICartCacheService
{
    private static readonly TimeSpan UserSlidingTtl = TimeSpan.FromDays(30);
    private static readonly TimeSpan GuestSlidingTtl = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task<CartResponse?> GetAsync(string ownerKey, CancellationToken cancellationToken)
    {
        var database = connectionMultiplexer.GetDatabase();
        var key = KeyFor(ownerKey);
        var value = await database.StringGetAsync(key);
        if (value.IsNullOrEmpty)
        {
            return null;
        }

        // Read resets the sliding clock too - the one place PostgreSQL's write-only updated_at
        // column can't (database-design.md).
        await database.KeyExpireAsync(key, SlidingTtlFor(ownerKey));
        return JsonSerializer.Deserialize<CartResponse>(value!, SerializerOptions);
    }

    public async Task SetAsync(CartResponse cart, CancellationToken cancellationToken)
    {
        var database = connectionMultiplexer.GetDatabase();
        var key = KeyFor(cart.OwnerKey);
        var json = JsonSerializer.Serialize(cart, SerializerOptions);
        await database.StringSetAsync(key, json, SlidingTtlFor(cart.OwnerKey));
    }

    public async Task RemoveAsync(string ownerKey, CancellationToken cancellationToken)
    {
        var database = connectionMultiplexer.GetDatabase();
        await database.KeyDeleteAsync(KeyFor(ownerKey));
    }

    private static string KeyFor(string ownerKey) => $"cart:{ownerKey}";

    private static TimeSpan SlidingTtlFor(string ownerKey) =>
        ownerKey.StartsWith("user:", StringComparison.Ordinal) ? UserSlidingTtl : GuestSlidingTtl;
}
