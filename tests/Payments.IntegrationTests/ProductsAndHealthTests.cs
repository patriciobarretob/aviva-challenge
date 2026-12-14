using System.Net;
using System.Net.Http.Json;

namespace Payments.IntegrationTests;

public class ProductsAndHealthTests : ApiTestBase
{
    private sealed record ProductDto(int Id, string Name, decimal UnitPrice);

    [Fact]
    public async Task Products_returns_the_catalog()
    {
        var products = await Client.GetFromJsonAsync<List<ProductDto>>("/api/products", Ct);

        Assert.Equal(8, products!.Count);
        Assert.Contains(products, p => p.Name == "Laptop Lenovo" && p.UnitPrice == 2221m);
    }

    [Fact]
    public async Task Health_is_ok()
    {
        var response = await Client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
