using System.Net;
using System.Net.Http.Json;
using Kart.Cart.Application.Common.Models;
using Kart.Cart.IntegrationTests.TestSupport;

namespace Kart.Cart.IntegrationTests;

public class CartEndpointsTests : IClassFixture<CartApiFactory>
{
    private readonly CartApiFactory _factory;

    public CartEndpointsTests(CartApiFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateGuestClient(string guestSessionId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Guest-Session-Id", guestSessionId);
        return client;
    }

    private HttpClient CreateUserClient(Guid userId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.TestSubHeaderName, userId.ToString());
        return client;
    }

    [Fact]
    public async Task GetCurrentCart_returns_an_empty_cart_when_the_caller_has_no_cart_yet()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());

        var response = await client.GetAsync("/v1/cart");
        var body = await response.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.Empty(body!.Items);
    }

    [Fact]
    public async Task GetCurrentCart_returns_401_when_neither_bearer_nor_guest_header_is_supplied()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/v1/cart");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AddCartItem_then_GetCurrentCart_reflects_the_addition_for_a_guest_session()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());

        var addResponse = await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 2 });
        var added = await addResponse.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);
        Assert.Single(added!.Items);
        Assert.Equal(2, added.Items[0].Quantity);

        var getResponse = await client.GetAsync("/v1/cart");
        var fetched = await getResponse.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Single(fetched!.Items);
        Assert.Equal(2, fetched.Items[0].Quantity);
    }

    [Fact]
    public async Task AddCartItem_twice_for_the_same_sku_is_additive()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());

        await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 2 });
        var second = await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 3 });
        var body = await second.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Single(body!.Items);
        Assert.Equal(5, body.Items[0].Quantity);
    }

    [Fact]
    public async Task SetCartItemQuantity_replaces_rather_than_adds()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());
        await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 5 });

        var response = await client.PutAsJsonAsync("/v1/cart/items/sku-1", new { quantity = 2 });
        var body = await response.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, body!.Items[0].Quantity);
    }

    [Fact]
    public async Task RemoveCartItem_is_idempotent_and_always_returns_204()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());
        await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 1 });

        var firstDelete = await client.DeleteAsync("/v1/cart/items/sku-1");
        var secondDelete = await client.DeleteAsync("/v1/cart/items/sku-1");

        Assert.Equal(HttpStatusCode.NoContent, firstDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, secondDelete.StatusCode);
    }

    [Fact]
    public async Task AddCartItem_with_a_stale_If_Match_returns_409_version_conflict()
    {
        var client = CreateGuestClient(Guid.NewGuid().ToString());
        await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 1 });

        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/cart/items")
        {
            Content = JsonContent.Create(new { sku = "sku-2", quantity = 1 })
        };
        request.Headers.IfMatch.ParseAdd("\"999\"");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task MergeGuestCartIntoUserCart_sums_overlapping_skus_and_deletes_the_guest_cart()
    {
        var guestSessionId = Guid.NewGuid().ToString();
        var userId = Guid.NewGuid();

        var guestClient = CreateGuestClient(guestSessionId);
        await guestClient.PostAsJsonAsync("/v1/cart/items", new { sku = "shared-sku", quantity = 2 });

        var userClient = CreateUserClient(userId);
        await userClient.PostAsJsonAsync("/v1/cart/items", new { sku = "shared-sku", quantity = 3 });

        userClient.DefaultRequestHeaders.Add("X-Guest-Session-Id", guestSessionId);
        var mergeResponse = await userClient.PostAsync("/v1/cart/merge", content: null);
        var merged = await mergeResponse.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Equal(HttpStatusCode.OK, mergeResponse.StatusCode);
        Assert.Single(merged!.Items);
        Assert.Equal(5, merged.Items[0].Quantity);

        var guestCartAfterMerge = await guestClient.GetAsync("/v1/cart");
        var guestBody = await guestCartAfterMerge.Content.ReadFromJsonAsync<CartResponse>();
        Assert.Empty(guestBody!.Items);
    }

    [Fact]
    public async Task CheckoutCart_fails_with_409_cart_empty_when_the_caller_has_no_items()
    {
        var client = CreateUserClient(Guid.NewGuid());

        var response = await client.PostAsync("/v1/cart/checkout", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CheckoutCart_succeeds_and_is_idempotent_on_repeat_calls()
    {
        var client = CreateUserClient(Guid.NewGuid());
        await client.PostAsJsonAsync("/v1/cart/items", new { sku = "sku-1", quantity = 1 });

        var first = await client.PostAsync("/v1/cart/checkout", content: null);
        var firstBody = await first.Content.ReadFromJsonAsync<CartResponse>();

        var second = await client.PostAsync("/v1/cart/checkout", content: null);
        var secondBody = await second.Content.ReadFromJsonAsync<CartResponse>();

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("CheckedOut", firstBody!.Status);
        Assert.Equal(firstBody.CartId, secondBody!.CartId);
    }
}
