using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Infrastructure.Messaging;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Shared.Messaging;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Kart.Cart.IntegrationTests.TestSupport;

/// <summary>
/// Full HTTP pipeline via <see cref="WebApplicationFactory{TEntryPoint}"/> — PostgreSQL swapped
/// for Sqlite in-memory, Redis/MongoDB swapped for in-process fakes, JWT bearer auth swapped for
/// <see cref="TestAuthHandler"/>, and every RabbitMQ-dependent hosted service removed (no real
/// broker in this environment) — kart-user-service's own IntegrationTests take the identical
/// approach for each of these dependencies.
/// </summary>
public sealed class CartApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private SqliteConnection _connection = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        // Force the server to start so ConfigureWebHost's DbContext override runs and creates
        // the in-memory Sqlite schema before any test issues an HTTP request.
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CartDbContext>().Database.EnsureCreatedAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _connection.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // A syntactically valid (but unreachable) gRPC address - StockValidationClient's
        // GrpcChannel is constructed eagerly with whatever address is configured, so this must
        // parse as a URI even though no Inventory service is running in this test environment;
        // the resulting connection-refused RpcException is exactly what exercises the
        // checkout-time fail-open path (design-decisions.md).
        builder.ConfigureAppConfiguration((_, configBuilder) => configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Grpc:InventoryServiceAddress"] = "http://127.0.0.1:1"
        }));

        builder.ConfigureServices(services =>
        {
            RemoveHostedService<RabbitMqTopologyStartupHostedService>(services);
            RemoveHostedService<OutboxRelayHostedService>(services);
            RemoveHostedService<ReadModelProjectionHostedService>(services);
            RemoveHostedService<InventoryReservationFailedConsumerHostedService>(services);
            RemoveHostedService<UserDataErasedConsumerHostedService>(services);
            RemoveHostedService<CartExpiryPurgeHostedService>(services);

            services.RemoveAll<DbContextOptions<CartDbContext>>();
            services.AddDbContext<CartDbContext>(options => options.UseSqlite(_connection));

            services.RemoveAll<ICartCacheService>();
            services.AddSingleton<ICartCacheService, InMemoryCartCacheService>();

            services.RemoveAll<ICartReadModelRepository>();
            services.AddSingleton<ICartReadModelRepository, InMemoryCartReadModelRepository>();

            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }

    private static void RemoveHostedService<T>(IServiceCollection services) where T : IHostedService
    {
        var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(T));
        if (descriptor is not null)
        {
            services.Remove(descriptor);
        }
    }
}
