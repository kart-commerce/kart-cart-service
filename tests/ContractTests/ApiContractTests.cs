using System.Net;
using Kart.Cart.IntegrationTests.TestSupport;
using YamlDotNet.RepresentationModel;

namespace Kart.Cart.ContractTests;

/// <summary>
/// Asserts the vendored <c>contracts/api-contract.yaml</c> still declares the expected
/// paths/operations, then exercises the same behavior live over HTTP against
/// <see cref="CartApiFactory"/> (kart-user-service's own ContractTests precedent) — catching a
/// divergence between the published contract and the actual running behavior in either
/// direction.
/// </summary>
public class ApiContractTests : IClassFixture<CartApiFactory>
{
    private readonly CartApiFactory _factory;
    private readonly YamlMappingNode _root;

    public ApiContractTests(CartApiFactory factory)
    {
        _factory = factory;

        var yaml = new YamlStream();
        using var reader = new StreamReader(Path.Combine(AppContext.BaseDirectory, "api-contract.yaml"));
        yaml.Load(reader);
        _root = (YamlMappingNode)yaml.Documents[0].RootNode;
    }

    [Theory]
    [InlineData("/v1/cart", "get")]
    [InlineData("/v1/cart/items", "post")]
    [InlineData("/v1/cart/items/{sku}", "put")]
    [InlineData("/v1/cart/items/{sku}", "delete")]
    [InlineData("/v1/cart/merge", "post")]
    [InlineData("/v1/cart/checkout", "post")]
    public void Contract_declares_every_documented_operation(string path, string verb)
    {
        var paths = (YamlMappingNode)_root.Children[new YamlScalarNode("paths")];
        Assert.True(paths.Children.ContainsKey(new YamlScalarNode(path)), $"api-contract.yaml is missing path '{path}'.");

        var operations = (YamlMappingNode)paths.Children[new YamlScalarNode(path)];
        Assert.True(operations.Children.ContainsKey(new YamlScalarNode(verb)), $"api-contract.yaml's '{path}' is missing the '{verb}' operation.");
    }

    [Fact]
    public void Contract_starts_at_v1_per_kart_conventions_api_versioning_policy()
    {
        var paths = (YamlMappingNode)_root.Children[new YamlScalarNode("paths")];
        Assert.All(paths.Children.Keys, key => Assert.StartsWith("/v1/", ((YamlScalarNode)key).Value));
    }

    [Fact]
    public async Task Live_GetCurrentCart_matches_the_contracts_documented_200_empty_cart_behavior()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Guest-Session-Id", Guid.NewGuid().ToString());

        var response = await client.GetAsync("/v1/cart");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Live_GetCurrentCart_matches_the_contracts_documented_401_behavior()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/v1/cart");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
