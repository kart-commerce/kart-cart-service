namespace Kart.Cart.Application.Common.Models;

/// <summary>
/// api-contract.yaml <c>CartResponse</c> — also the exact shape of the <c>cart_read_model</c>
/// MongoDB document and the Redis cache-aside value (database-design.md's amendment: "a direct,
/// whole-document reflection of the single Cart aggregate"), so this one type serves the storage
/// shape and the HTTP response shape rather than duplicating it as parallel DTOs (kart-user-service
/// precedent).
/// </summary>
public sealed record CartResponse(
    Guid CartId,
    string OwnerKey,
    string OwnerType,
    string Status,
    long Version,
    IReadOnlyList<CartLineItemResponse> Items,
    DateTimeOffset LastUpdatedAt);

public sealed record CartLineItemResponse(string Sku, int Quantity, string Availability);
