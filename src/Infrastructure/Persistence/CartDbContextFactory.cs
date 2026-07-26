using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Kart.Cart.Infrastructure.Persistence;

/// <summary>Design-time-only factory for <c>dotnet ef migrations add</c> — never used at
/// runtime (matches kart-user-service's <c>UserDbContextFactory</c> pattern exactly).</summary>
public sealed class CartDbContextFactory : IDesignTimeDbContextFactory<CartDbContext>
{
    public CartDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CART_DB_CONNECTION_STRING")
            ?? "Host=localhost;Port=5432;Database=kart_cart;Username=postgres;Password=postgres";

        var optionsBuilder = new DbContextOptionsBuilder<CartDbContext>();
        optionsBuilder.UseNpgsql(connectionString);
        return new CartDbContext(optionsBuilder.Options);
    }
}
