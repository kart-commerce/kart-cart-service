using Kart.Cart.Application.Common.Models;

namespace Kart.Cart.Application.Common.Interfaces;

/// <summary>
/// The MongoDB <c>cart_read_model</c> collection (database-design.md's amendment) — the
/// eventually-consistent CQRS query side, sharded on <c>ownerKey</c>. Application owns the
/// interface; Infrastructure implements it against the MongoDB driver — the same "Application
/// owns the interface" pattern already used for <see cref="ICartDbContext"/> on the write side.
/// </summary>
public interface ICartReadModelRepository
{
    Task<CartResponse?> GetByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken);

    /// <summary>Whole-document upsert keyed by <c>cartId</c> — idempotent by construction, the
    /// read-model projector's own re-projection mechanism.</summary>
    Task UpsertAsync(CartResponse cart, CancellationToken cancellationToken);

    /// <summary>Used by the <c>UserDataErased</c> handler (ADR-0016) to remove every read-model
    /// document owned by an erased <c>userId</c>.</summary>
    Task DeleteByOwnerKeyAsync(string ownerKey, CancellationToken cancellationToken);
}
