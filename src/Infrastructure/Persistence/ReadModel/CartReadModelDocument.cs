using MongoDB.Bson.Serialization.Attributes;

namespace Kart.Cart.Infrastructure.Persistence.ReadModel;

/// <summary>
/// database-design.md's amended <c>cart_read_model</c> document shape — "a direct,
/// whole-document reflection of the single Cart aggregate," one document per <c>cartId</c>,
/// <b>sharded on <see cref="OwnerKey"/></b> (the same discriminator used for the Redis cache
/// key) so single-owner point lookups distribute evenly across shards.
/// </summary>
public sealed class CartReadModelDocument
{
    [BsonId]
    public Guid Id { get; set; }

    public string OwnerKey { get; set; } = string.Empty;
    public string OwnerType { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public long Version { get; set; }
    public List<CartLineItemDocument> Items { get; set; } = new();
    public DateTime LastUpdatedAt { get; set; }
}

public sealed class CartLineItemDocument
{
    public string Sku { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string Availability { get; set; } = string.Empty;
}
