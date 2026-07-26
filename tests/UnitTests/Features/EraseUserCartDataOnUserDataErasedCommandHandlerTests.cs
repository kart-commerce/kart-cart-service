using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.Application.Features.EraseUserCartDataOnUserDataErased;
using Kart.Cart.Infrastructure.Persistence;
using Kart.Shared.Auditing;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Kart.Cart.UnitTests.Features;

public class EraseUserCartDataOnUserDataErasedCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);

    private static CartDbContext CreateInMemoryDbContext() =>
        new(new DbContextOptionsBuilder<CartDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Deletes_every_cart_owned_by_the_user_regardless_of_status()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();

        var activeCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        activeCart.AddOrIncrementItem("sku-1", 1, Now, userId.ToString());

        var checkedOutCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, userId.ToString());
        checkedOutCart.AddOrIncrementItem("sku-2", 1, Now, userId.ToString());
        checkedOutCart.Checkout(Now, userId.ToString());

        dbContext.Carts.AddRange(activeCart, checkedOutCart);
        await dbContext.SaveChangesAsync();

        var cache = Substitute.For<ICartCacheService>();
        var readModel = Substitute.For<ICartReadModelRepository>();
        var auditLogWriter = Substitute.For<IAuditLogWriter>();
        var handler = new EraseUserCartDataOnUserDataErasedCommandHandler(dbContext, cache, readModel, auditLogWriter);

        await handler.Handle(new EraseUserCartDataOnUserDataErasedCommand(userId), CancellationToken.None);

        Assert.Empty(await dbContext.Carts.ToListAsync());
        var ownerKey = $"user:{userId}";
        await cache.Received(1).RemoveAsync(ownerKey, Arg.Any<CancellationToken>());
        await readModel.Received(1).DeleteByOwnerKeyAsync(ownerKey, Arg.Any<CancellationToken>());
        await auditLogWriter.Received(1).WriteAsync(Arg.Any<AuditLogEntry>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Is_a_no_op_when_the_user_has_no_cart_left_to_erase()
    {
        await using var dbContext = CreateInMemoryDbContext();
        var userId = Guid.NewGuid();

        var cache = Substitute.For<ICartCacheService>();
        var readModel = Substitute.For<ICartReadModelRepository>();
        var auditLogWriter = Substitute.For<IAuditLogWriter>();
        var handler = new EraseUserCartDataOnUserDataErasedCommandHandler(dbContext, cache, readModel, auditLogWriter);

        await handler.Handle(new EraseUserCartDataOnUserDataErasedCommand(userId), CancellationToken.None);

        await auditLogWriter.DidNotReceive().WriteAsync(Arg.Any<AuditLogEntry>(), Arg.Any<CancellationToken>());
    }
}
