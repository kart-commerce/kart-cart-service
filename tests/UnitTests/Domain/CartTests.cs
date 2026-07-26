using Kart.Cart.Domain.Enums;

namespace Kart.Cart.UnitTests.Domain;

public class CartTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);
    private const string Actor = "actor-1";

    [Fact]
    public void CreateForUser_sets_owner_and_active_status()
    {
        var userId = Guid.NewGuid();
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(userId, Now, Actor);

        Assert.Equal(userId, cart.UserId);
        Assert.Null(cart.GuestSessionId);
        Assert.Equal(CartOwnerType.User, cart.OwnerType);
        Assert.Equal(CartStatus.Active, cart.Status);
        Assert.Equal(1, cart.Version);
        Assert.Empty(cart.Items);
    }

    [Fact]
    public void CreateForGuest_sets_owner_key_with_guest_prefix()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForGuest("guest-session-1", Now, Actor);

        Assert.Equal(CartOwnerType.Guest, cart.OwnerType);
        Assert.Equal("guest:guest-session-1", cart.OwnerKey);
    }

    [Fact]
    public void AddOrIncrementItem_creates_new_line_for_new_sku()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);

        var result = cart.AddOrIncrementItem("sku-1", 2, Now, Actor);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(cart.Items);
        Assert.Equal("sku-1", item.Sku);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(LineItemAvailability.Available, item.Availability);
    }

    [Fact]
    public void AddOrIncrementItem_is_additive_onto_an_existing_line_for_the_same_sku()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 2, Now, Actor);

        cart.AddOrIncrementItem("sku-1", 3, Now, Actor);

        var item = Assert.Single(cart.Items);
        Assert.Equal(5, item.Quantity);
    }

    [Fact]
    public void AddOrIncrementItem_rejects_a_new_distinct_sku_once_the_100_item_cap_is_reached()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        for (var i = 0; i < Kart.Cart.Domain.Entities.Cart.MaxLineItems; i++)
        {
            Assert.True(cart.AddOrIncrementItem($"sku-{i}", 1, Now, Actor).IsSuccess);
        }

        var result = cart.AddOrIncrementItem("sku-overflow", 1, Now, Actor);

        Assert.True(result.IsFailure);
        Assert.Equal("cart_line_item_limit_exceeded", result.Error.Code);
        Assert.Equal(Kart.Cart.Domain.Entities.Cart.MaxLineItems, cart.Items.Count);
    }

    [Fact]
    public void AddOrIncrementItem_does_not_count_an_existing_sku_against_the_cap()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        for (var i = 0; i < Kart.Cart.Domain.Entities.Cart.MaxLineItems; i++)
        {
            cart.AddOrIncrementItem($"sku-{i}", 1, Now, Actor);
        }

        var result = cart.AddOrIncrementItem("sku-0", 1, Now, Actor);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, cart.Items.Single(i => i.Sku == "sku-0").Quantity);
    }

    [Fact]
    public void SetItemQuantity_replaces_rather_than_adds_onto_an_existing_line()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 5, Now, Actor);

        cart.SetItemQuantity("sku-1", 2, Now, Actor);

        Assert.Equal(2, cart.Items.Single().Quantity);
    }

    [Fact]
    public void RemoveItem_is_a_no_op_when_the_sku_is_already_absent()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);

        cart.RemoveItem("does-not-exist", Now, Actor);

        Assert.Empty(cart.Items);
    }

    [Fact]
    public void MergeGuestCart_sums_quantities_on_overlapping_skus_and_unions_distinct_skus()
    {
        var userCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        userCart.AddOrIncrementItem("shared-sku", 2, Now, Actor);
        userCart.AddOrIncrementItem("user-only-sku", 1, Now, Actor);

        var guestCart = Kart.Cart.Domain.Entities.Cart.CreateForGuest("guest-1", Now, Actor);
        guestCart.AddOrIncrementItem("shared-sku", 3, Now, Actor);
        guestCart.AddOrIncrementItem("guest-only-sku", 4, Now, Actor);

        userCart.MergeGuestCart(guestCart, Now, Actor);

        Assert.Equal(3, userCart.Items.Count);
        Assert.Equal(5, userCart.Items.Single(i => i.Sku == "shared-sku").Quantity);
        Assert.Equal(1, userCart.Items.Single(i => i.Sku == "user-only-sku").Quantity);
        Assert.Equal(4, userCart.Items.Single(i => i.Sku == "guest-only-sku").Quantity);
    }

    [Fact]
    public void MergeGuestCart_drops_lowest_quantity_overflow_when_the_cap_would_be_exceeded()
    {
        var userCart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        for (var i = 0; i < Kart.Cart.Domain.Entities.Cart.MaxLineItems - 1; i++)
        {
            userCart.AddOrIncrementItem($"sku-{i}", 10, Now, Actor);
        }

        var guestCart = Kart.Cart.Domain.Entities.Cart.CreateForGuest("guest-1", Now, Actor);
        guestCart.AddOrIncrementItem("guest-sku-a", 1, Now, Actor);
        guestCart.AddOrIncrementItem("guest-sku-b", 2, Now, Actor);

        userCart.MergeGuestCart(guestCart, Now, Actor);

        Assert.Equal(Kart.Cart.Domain.Entities.Cart.MaxLineItems, userCart.Items.Count);
        Assert.DoesNotContain(userCart.Items, i => i.Sku == "guest-sku-a");
        Assert.Contains(userCart.Items, i => i.Sku == "guest-sku-b");
    }

    [Fact]
    public void Checkout_fails_on_an_empty_cart()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);

        var result = cart.Checkout(Now, Actor);

        Assert.True(result.IsFailure);
        Assert.Equal("cart_empty", result.Error.Code);
    }

    [Fact]
    public void Checkout_transitions_to_checked_out_and_is_idempotent_on_repeat_calls()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 1, Now, Actor);

        var first = cart.Checkout(Now, Actor);
        var versionAfterFirstCheckout = cart.Version;
        var second = cart.Checkout(Now, Actor);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(CartStatus.CheckedOut, cart.Status);
        Assert.Equal(versionAfterFirstCheckout, cart.Version);
    }

    [Fact]
    public void AddOrIncrementItem_fails_once_the_cart_has_checked_out()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 1, Now, Actor);
        cart.Checkout(Now, Actor);

        var result = cart.AddOrIncrementItem("sku-2", 1, Now, Actor);

        Assert.True(result.IsFailure);
        Assert.Equal(CartStatus.CheckedOut, cart.Status);
    }

    [Fact]
    public void ApplyInventoryReservationFailed_flags_the_matching_line_only_while_active()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 1, Now, Actor);

        cart.ApplyInventoryReservationFailed("sku-1", Now);

        Assert.Equal(LineItemAvailability.FlaggedUnavailable, cart.Items.Single().Availability);
    }

    [Fact]
    public void ApplyInventoryReservationFailed_is_a_no_op_once_checked_out()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 1, Now, Actor);
        cart.Checkout(Now, Actor);
        var versionAfterCheckout = cart.Version;

        cart.ApplyInventoryReservationFailed("sku-1", Now);

        Assert.Equal(LineItemAvailability.Available, cart.Items.Single().Availability);
        Assert.Equal(versionAfterCheckout, cart.Version);
    }

    [Fact]
    public void ClearAvailabilityFlag_clears_a_previously_flagged_line()
    {
        var cart = Kart.Cart.Domain.Entities.Cart.CreateForUser(Guid.NewGuid(), Now, Actor);
        cart.AddOrIncrementItem("sku-1", 1, Now, Actor);
        cart.ApplyInventoryReservationFailed("sku-1", Now);

        cart.ClearAvailabilityFlag("sku-1", Now, Actor);

        Assert.Equal(LineItemAvailability.Available, cart.Items.Single().Availability);
    }
}
