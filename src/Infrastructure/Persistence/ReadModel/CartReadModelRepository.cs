using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using MongoDB.Driver;

namespace Kart.Cart.Infrastructure.Persistence.ReadModel;

public sealed class CartReadModelRepository(IMongoCollection<CartReadModelDocument> collection) : ICartReadModelRepository
{
    public async Task<CartResponse?> GetByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken)
    {
        // Active carts are looked up one at a time by their owner - filtering on OwnerKey (the
        // shard key) keeps this a single-shard targeted query rather than a scatter-gather.
        var document = await collection.Find(d => d.OwnerKey == ownerKey && d.Status == "Active")
            .FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : ToResponse(document);
    }

    public async Task UpsertAsync(CartResponse cart, CancellationToken cancellationToken)
    {
        var mapped = ToDocument(cart);

        // Filter includes the shard key (OwnerKey) alongside the document id, per
        // kart-product-service's own shard-key-aware upsert-filter precedent - required for a
        // single-document write to route to one shard instead of a scatter-gather.
        var filter = Builders<CartReadModelDocument>.Filter.And(
            Builders<CartReadModelDocument>.Filter.Eq(d => d.Id, mapped.Id),
            Builders<CartReadModelDocument>.Filter.Eq(d => d.OwnerKey, mapped.OwnerKey));

        await collection.ReplaceOneAsync(filter, mapped, new ReplaceOptions { IsUpsert = true }, cancellationToken);
    }

    public async Task DeleteByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken)
    {
        await collection.DeleteManyAsync(d => d.OwnerKey == ownerKey, cancellationToken);
    }

    private static CartResponse ToResponse(CartReadModelDocument document) => new(
        CartId: document.Id,
        OwnerKey: document.OwnerKey,
        OwnerType: document.OwnerType,
        Status: document.Status,
        Version: document.Version,
        Items: document.Items.Select(i => new CartLineItemResponse(i.Sku, i.Quantity, i.Availability)).ToList(),
        LastUpdatedAt: new DateTimeOffset(document.LastUpdatedAt, TimeSpan.Zero));

    private static CartReadModelDocument ToDocument(CartResponse response) => new()
    {
        Id = response.CartId,
        OwnerKey = response.OwnerKey,
        OwnerType = response.OwnerType,
        Status = response.Status,
        Version = response.Version,
        Items = response.Items.Select(i => new CartLineItemDocument { Sku = i.Sku, Quantity = i.Quantity, Availability = i.Availability }).ToList(),
        LastUpdatedAt = response.LastUpdatedAt.UtcDateTime
    };
}
