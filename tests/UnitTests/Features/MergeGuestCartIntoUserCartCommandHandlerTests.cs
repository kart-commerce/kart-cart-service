using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Features.MergeGuestCartIntoUserCart;
using Kart.Cart.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Kart.Cart.UnitTests.Features;

public class MergeGuestCartIntoUserCartCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);

    private static CartDbContext CreateInMemoryDbContext() =>
        new(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Merges_the_guest_cart_into_the_user_cart_and_deletes_the_guest_cart()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();

        var guestCart = Kart.Cart.Domain.Entities.Cart.CreateForGuest("guest-1", Now, "guest-1");
        guestCart.AddOrIncrementItem("sku-1", 3, Now, "guest-1");
        dbContext.Carts.Add(guestCart);
        await dbContext.SaveChangesAsync();

        var cache = Substitute.For<ICartCacheService>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);
        var handler = new MergeGuestCartIntoUserCartCommandHandler(dbContext, cache, dateTimeProvider, NullLogger<MergeGuestCartIntoUserCartCommandHandler>.Instance);

        var result = await handler.Handle(new MergeGuestCartIntoUserCartCommand(userId, "guest-1", userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value.Items);
        Assert.Equal(3, result.Value.Items[0].Quantity);
        Assert.False(await dbContext.Carts.AnyAsync(c => c.GuestSessionId == "guest-1"));
    }

    [Fact]
    public async Task Is_naturally_idempotent_when_the_guest_cart_no_longer_exists()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();
        var userCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        userCart.AddOrIncrementItem("sku-1", 1, Now, userId.ToString());
        dbContext.Carts.Add(userCart);
        await dbContext.SaveChangesAsync();

        var cache = Substitute.For<ICartCacheService>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);
        var handler = new MergeGuestCartIntoUserCartCommandHandler(dbContext, cache, dateTimeProvider, NullLogger<MergeGuestCartIntoUserCartCommandHandler>.Instance);

        var result = await handler.Handle(new MergeGuestCartIntoUserCartCommand(userId, "already-merged-guest", userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value.Items);
    }
}
