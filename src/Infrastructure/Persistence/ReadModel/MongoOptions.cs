namespace Kart.Cart.Infrastructure.Persistence.ReadModel;

public sealed class MongoOptions
{
    public const string SectionName = "Mongo";

    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "kart_cart";
    public string CollectionName { get; set; } = "cart_read_model";
}
