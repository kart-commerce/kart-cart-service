using Kart.Cart.Application.Features.PurgeExpiredCarts;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kart.Cart.Infrastructure.Messaging;

/// <summary>
/// CART-9's scheduler: database-design.md's Soft-Expiry Purge Job says "cadence: daily is
/// sufficient — this is a storage-reclamation concern, not a user-facing latency path." A
/// simple in-process timer is enough — no external scheduler/cron dependency needed for a job
/// this infrequent and this tolerant of a missed run.
/// </summary>
public sealed class CartExpiryPurgeHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<CartExpiryPurgeHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await sender.Send(new PurgeExpiredCartsCommand(), stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cart soft-expiry purge run failed; will retry on the next scheduled cycle.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }
}
