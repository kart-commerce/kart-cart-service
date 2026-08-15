using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Features.CheckoutCart;
using Kart.Cart.Domain.Enums;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Shared.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Kart.Cart.UnitTests.Features;

public class CheckoutCartCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);

    private static CartDbContext CreateInMemoryDbContext() =>
        new(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static CheckoutCartCommandHandler CreateHandler(
        CartDbContext dbContext, ICartCacheService? cache = null, IStockValidationClient? stockClient = null)
    {
        cache ??= Substitute.For<ICartCacheService>();
        if (stockClient is null)
        {
            stockClient = Substitute.For<IStockValidationClient>();
            stockClient.IsSufficientAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(true);
        }

        var auditLogWriter = Substitute.For<IAuditLogWriter>();
        var dateTimeProvider = Substitute.For<IDateTimeProvider>();
        dateTimeProvider.UtcNow.Returns(Now);

        return new CheckoutCartCommandHandler(dbContext, cache, stockClient, auditLogWriter, dateTimeProvider, NullLogger<CheckoutCartCommandHandler>.Instance);
    }

    [Fact]
    public async Task Fails_with_cart_empty_when_the_caller_has_no_cart_at_all()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();

        var result = await CreateHandler(dbContext).Handle(new CheckoutCartCommand(userId, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("cart_empty", result.Error.Code);
    }

    [Fact]
    public async Task Transitions_an_active_cart_with_items_to_checked_out_and_writes_a_CartCheckedOut_outbox_row()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        cart.AddOrIncrementItem("sku-1", 2, Now, userId.ToString());
        dbContext.Carts.Add(cart);
        await dbContext.SaveChangesAsync();

        var result = await CreateHandler(dbContext).Handle(new CheckoutCartCommand(userId, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("CheckedOut", result.Value.Status);

        var outboxEvent = await dbContext.OutboxEvents.SingleAsync();
        Assert.Equal("CartCheckedOut", outboxEvent.EventType);
    }

    [Fact]
    public async Task Repeat_checkout_on_an_already_checked_out_cart_is_a_no_op_that_does_not_re_publish()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        cart.AddOrIncrementItem("sku-1", 1, Now, userId.ToString());
        cart.Checkout(Now, userId.ToString());
        dbContext.Carts.Add(cart);
        await dbContext.SaveChangesAsync();

        var result = await CreateHandler(dbContext).Handle(new CheckoutCartCommand(userId, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(dbContext.OutboxEvents);
    }

    [Fact]
    public async Task Flags_a_line_unavailable_when_the_stock_validation_client_reports_insufficient_stock()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        cart.AddOrIncrementItem("sku-1", 1, Now, userId.ToString());
        dbContext.Carts.Add(cart);
        await dbContext.SaveChangesAsync();

        var stockClient = Substitute.For<IStockValidationClient>();
        stockClient.IsSufficientAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateHandler(dbContext, stockClient: stockClient).Handle(new CheckoutCartCommand(userId, userId.ToString()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(nameof(LineItemAvailability.FlaggedUnavailable), result.Value.Items[0].Availability);
    }
}
