using System.Net;
using System.Net.Http.Json;

namespace Payments.IntegrationTests;

public sealed record QuoteLineDto(string Provider, decimal Fee);

public sealed record QuoteDto(decimal Amount, string Provider, decimal Fee, List<QuoteLineDto> Ranking);

public class QuoteTests : ApiTestBase
{
    [Fact]
    public async Task Quote_returns_the_chosen_provider_its_fee_and_the_ranking()
    {
        var response = await Client.PostAsJsonAsync("/api/orders/quote", Body("Card", 2221m, 1200m), Ct);
        var quote = await response.Content.ReadFromJsonAsync<QuoteDto>(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3421m, quote!.Amount);
        Assert.Equal("PagaFacil", quote.Provider);
        Assert.Equal(34.21m, quote.Fee);
        Assert.Equal([new QuoteLineDto("PagaFacil", 34.21m), new QuoteLineDto("CazaPagos", 51.32m)], quote.Ranking);
    }

    [Fact]
    public async Task Quote_needs_no_idempotency_key_and_creates_nothing()
    {
        await Client.PostAsJsonAsync("/api/orders/quote", Body("Cash", 100m), Ct);

        var list = await Client.GetFromJsonAsync<List<OrderDto>>("/api/orders", Ct);
        Assert.Empty(list!);
        Assert.Equal(0, Factory.PagaFacil.CreateCalls);
    }

    [Fact]
    public async Task Invalid_quote_is_400()
    {
        var response = await Client.PostAsJsonAsync("/api/orders/quote", Body("Cash", 0m), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public class QuoteWithOneProviderTests() : ApiTestBase(onlyPagaFacil: true)
{
    [Fact]
    public async Task Quote_for_a_method_without_provider_is_422()
    {
        var response = await Client.PostAsJsonAsync("/api/orders/quote", Body("Transfer", 100m), Ct);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}
