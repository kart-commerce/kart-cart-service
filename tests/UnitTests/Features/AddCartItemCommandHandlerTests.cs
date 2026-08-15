using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.Application.Features.AddCartItem;
using Kart.Cart.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Kart.Cart.UnitTests.Features;

public class AddCartItemCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);

    private static CartDbContext CreateInMemoryDbContext() =>
        new(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Creates_a_new_cart_and_line_item_when_the_caller_has_no_active_cart_yet()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var cache = Substitute.For<ICartCacheService>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);
        var handler = new AddCartItemCommandHandler(dbContext, cache, dateTimeProvider, NullLogger<AddCartItemCommandHandler>.Instance);
        var userId = Guid.NewGuid();

        var result = await handler.Handle(new AddCartItemCommand(userId, null, "sku-1", 2, null, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value.Items);
        Assert.Equal(2, result.Value.Items[0].Quantity);
        Assert.Equal(1, await dbContext.Carts.CountAsync());
        await cache.Received(1).SetAsync(Arg.Any<CartResponse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rejects_a_stale_If_Match_version_with_a_conflict()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var cache = Substitute.For<ICartCacheService>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);
        var handler = new AddCartItemCommandHandler(dbContext, cache, dateTimeProvider, NullLogger<AddCartItemCommandHandler>.Instance);
        var userId = Guid.NewGuid();

        var existingCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        dbContext.Carts.Add(existingCart);
        await dbContext.SaveChangesAsync();

        var result = await handler.Handle(
            new AddCartItemCommand(userId, null, "sku-1", 1, IfMatchVersion: 999, userId.ToString()),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("version_conflict", result.Error.Code);
    }

    [Fact]
    public async Task Rejects_a_new_distinct_sku_once_the_100_item_cap_is_reached()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var cache = Substitute.For<ICartCacheService>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);
        var handler = new AddCartItemCommandHandler(dbContext, cache, dateTimeProvider, NullLogger<AddCartItemCommandHandler>.Instance);
        var userId = Guid.NewGuid();

        var fullCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        for (var i = 0; i < Kart.Cart.Domain.Entities.Cart.MaxLineItems; i++)
        {
            fullCart.AddOrIncrementItem($"sku-{i}", 1, Now, userId.ToString());
        }

        dbContext.Carts.Add(fullCart);
        await dbContext.SaveChangesAsync();

        var result = await handler.Handle(new AddCartItemCommand(userId, null, "sku-overflow", 1, null, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("cart_line_item_limit_exceeded", result.Error.Code);
    }
}
