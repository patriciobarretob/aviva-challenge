using System.Text.Json;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;
using Payments.Infrastructure.Providers;

namespace Payments.UnitTests.Infrastructure.Providers;

public class CazaPagosProviderTests
{
    private readonly StubHttpHandler _http = new();
    private readonly CazaPagosProvider _provider;

    public CazaPagosProviderTests() => _provider = new CazaPagosProvider(new StubHttpClientFactory(_http));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Respuesta real del create (probe 2026-12-14), con createdBy reemplazado.
    private const string CreatedTransfer = """
        {
          "orderId": "qVFCjU7U1p",
          "amount": 825.125,
          "status": "Pending",
          "method": "Transfer",
          "fees": [ { "title": "Sales Commision", "amount": 17.5 } ],
          "taxes": [ { "tax": "IVA", "amount": 107.625 } ],
          "products": [ { "name": "Probe item", "unitPrice": 700 } ],
          "createdDate": "2026-12-14T21:00:15.6126311+00:00",
          "createdBy": "echoed-key"
        }
        """;

    [Fact]
    public void Name_matches_the_fee_policy()
    {
        Assert.Equal(CazaPagosFeePolicy.Name, _provider.Name);
    }

    [Fact]
    public async Task Create_maps_fee_title_and_taxes_and_rounds_them()
    {
        _http.RespondJson(CreatedTransfer);

        var order = await _provider.CreateAsync(PaymentMethod.Transfer, [new Product("Probe item", 700m)], Ct);

        Assert.Equal("/Order", _http.Requests[0].PathAndQuery);
        Assert.Equal(StubHttpClientFactory.ApiKey, _http.Requests[0].ApiKey);
        Assert.Equal("qVFCjU7U1p", order.Id);
        Assert.Equal(PaymentMethod.Transfer, order.Method);
        Assert.Equal([new OrderFee("Sales Commision", 17.50m)], order.Fees);
        Assert.Equal([new OrderTax("IVA", 107.63m)], order.Taxes);
    }

    [Fact]
    public async Task Card_travels_as_CreditCard_and_comes_back_as_Card()
    {
        _http.RespondJson(CreatedTransfer.Replace("\"Transfer\"", "\"CreditCard\""));

        var order = await _provider.CreateAsync(PaymentMethod.Card, [new Product("Probe item", 700m)], Ct);

        using var body = JsonDocument.Parse(_http.Requests[0].Body!);
        Assert.Equal("CreditCard", body.RootElement.GetProperty("method").GetString());
        Assert.Equal(PaymentMethod.Card, order.Method);
    }

    [Fact]
    public async Task Create_refuses_Cash_without_calling_the_provider()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            _provider.CreateAsync(PaymentMethod.Cash, [new Product("A", 10m)], Ct));

        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Order_without_taxes_maps_to_an_empty_list()
    {
        _http.RespondJson(CreatedTransfer.Replace("\"taxes\": [ { \"tax\": \"IVA\", \"amount\": 107.625 } ],", ""));

        var order = await _provider.GetAsync("qVFCjU7U1p", Ct);

        Assert.Equal("/Order/qVFCjU7U1p", _http.Requests[0].PathAndQuery);
        Assert.Empty(order!.Taxes);
    }

    [Theory]
    [InlineData("\"status\": \"Pending\",", "")]
    [InlineData("\"Pending\"", "\"None\"")]
    [InlineData("\"Pending\"", "null")]
    public async Task A_missing_or_None_status_is_an_unreadable_response(string from, string to)
    {
        _http.RespondJson(CreatedTransfer.Replace(from, to));

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => _provider.GetAsync("x", Ct));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task Pay_puts_to_payment()
    {
        await _provider.PayAsync("qVFCjU7U1p", Ct);

        Assert.Equal(HttpMethod.Put, _http.Requests[0].Method);
        Assert.Equal("/payment?id=qVFCjU7U1p", _http.Requests[0].PathAndQuery);
    }

    [Fact]
    public async Task Cancel_puts_to_cancellation()
    {
        await _provider.CancelAsync("qVFCjU7U1p", Ct);

        Assert.Equal(HttpMethod.Put, _http.Requests[0].Method);
        Assert.Equal("/cancellation?id=qVFCjU7U1p", _http.Requests[0].PathAndQuery);
    }

    [Fact]
    public async Task Quote_posts_to_Order_Quote_and_returns_the_rounded_fees_and_taxes()
    {
        _http.RespondJson("""
            { "fees": [ { "title": "Sales Commision", "amount": 22.500149999999998 } ],
              "taxes": [ { "tax": "IVA", "amount": 228.3765225 } ],
              "orderTotal": 1750.8866725 }
            """);

        var quote = await _provider.QuoteAsync(PaymentMethod.Card, [new Product("A", 1500.01m)], Ct);

        Assert.Equal("/Order/Quote", _http.Requests[0].PathAndQuery);
        Assert.Equal([new OrderFee("Sales Commision", 22.50m)], quote.Fees);
        Assert.Equal([new OrderTax("IVA", 228.38m)], quote.Taxes);
    }
}
