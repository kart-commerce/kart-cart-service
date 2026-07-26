using Kart.Cart.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kart.Cart.Application.Common.Interfaces;

/// <summary>Application owns the interface, Infrastructure implements it (matches
/// kart-user-service's <c>IUserDbContext</c> pattern) — keeps Application/Domain free of any EF
/// Core provider dependency beyond the abstractions package.</summary>
public interface ICartDbContext
{
    DbSet<Domain.Entities.Cart> Carts { get; }
    DbSet<CartLineItem> CartLineItems { get; }
    DbSet<OutboxEvent> OutboxEvents { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
