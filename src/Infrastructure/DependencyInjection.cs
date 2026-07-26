using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Infrastructure.Caching;
using Kart.Cart.Infrastructure.Grpc;
using Kart.Cart.Infrastructure.Messaging;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Cart.Infrastructure.Persistence.ReadModel;
using Kart.Cart.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace Kart.Cart.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();

        // --- AuthN: this service validates Identity-issued JWTs, it never mints them ----------
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName));
        services.AddMemoryCache();
        services.AddHttpClient(nameof(JwksSigningKeyResolver));
        services.AddSingleton<JwksSigningKeyResolver>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwksSigningKeyResolver, IOptions<JwtOptions>>((options, resolver, jwtOptions) =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Value.Issuer,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    IssuerSigningKeyResolver = (_, _, kid, _) => resolver.ResolveSigningKeys(kid)
                };
            });
        services.AddAuthorization();

        // --- PostgreSQL write side (source of truth, RLS-scoped) -----------------------------
        services.AddScoped<CurrentPrincipalConnectionInterceptor>();
        services.AddDbContext<CartDbContext>((sp, options) =>
        {
            options.UseNpgsql(configuration.GetConnectionString("CartDb"));
            options.AddInterceptors(sp.GetRequiredService<CurrentPrincipalConnectionInterceptor>());
        });
        services.AddScoped<ICartDbContext>(sp => sp.GetRequiredService<CartDbContext>());

        // --- MongoDB read side (sharded, denormalized CQRS query side) ----------------------
        services.AddOptions<MongoOptions>().Bind(configuration.GetSection(MongoOptions.SectionName));
        services.AddSingleton<IMongoClient>(sp => new MongoClient(sp.GetRequiredService<IOptions<MongoOptions>>().Value.ConnectionString));
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return sp.GetRequiredService<IMongoClient>().GetDatabase(options.DatabaseName);
        });
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return sp.GetRequiredService<IMongoDatabase>().GetCollection<CartReadModelDocument>(options.CollectionName);
        });
        services.AddScoped<ICartReadModelRepository, CartReadModelRepository>();

        // --- Redis cache-aside in front of the Mongo read model -------------------------------
        services.AddOptions<RedisOptions>().Bind(configuration.GetSection(RedisOptions.SectionName));
        services.AddSingleton<IConnectionMultiplexer>(sp =>
            ConnectionMultiplexer.Connect(sp.GetRequiredService<IOptions<RedisOptions>>().Value.ConnectionString));
        services.AddScoped<ICartCacheService, RedisCartCacheService>();

        // --- gRPC checkout-time stock validation (fail-open, circuit-broken) ------------------
        services.AddOptions<GrpcOptions>().Bind(configuration.GetSection(GrpcOptions.SectionName));
        services.AddSingleton<IStockValidationClient, StockValidationClient>();

        // --- Config-driven message bus (BRD §9) -----------------------------------------------
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
            var manifestPath = Path.IsPathRooted(options.ManifestPath)
                ? options.ManifestPath
                : Path.Combine(AppContext.BaseDirectory, options.ManifestPath);
            return MessageBusManifestLoader.Load(manifestPath);
        });
        services.AddSingleton<IConnectionFactory>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
            return new ConnectionFactory { HostName = options.HostName, DispatchConsumersAsync = true };
        });

        services.AddHostedService<RabbitMqTopologyStartupHostedService>();
        services.AddHostedService<OutboxRelayHostedService>();
        services.AddHostedService<ReadModelProjectionHostedService>();
        services.AddHostedService<InventoryReservationFailedConsumerHostedService>();
        services.AddHostedService<UserDataErasedConsumerHostedService>();
        services.AddHostedService<CartExpiryPurgeHostedService>();

        return services;
    }
}
