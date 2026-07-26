using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kart.Cart.Infrastructure.Persistence;

public sealed class CartDbContext(DbContextOptions<CartDbContext> options) : DbContext(options), ICartDbContext
{
    public DbSet<Domain.Entities.Cart> Carts => Set<Domain.Entities.Cart>();
    public DbSet<CartLineItem> CartLineItems => Set<CartLineItem>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("pgcrypto");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CartDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
