using System.Net;
using System.Text.Json;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;
using Payments.Infrastructure.Providers;

namespace Payments.UnitTests.Infrastructure.Providers;

public class PagaFacilProviderTests
{
    private readonly StubHttpHandler _http = new();
    private readonly PagaFacilProvider _provider;

    public PagaFacilProviderTests() => _provider = new PagaFacilProvider(new StubHttpClientFactory(_http));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Respuesta real del create (probe 2026-12-14), con createdBy reemplazado.
    private const string CreatedCard = """
        {
          "orderId": "1a3a6a0b-61f5-491c-93f9-49f50d7ad26a",
          "amount": 1212,
          "status": "Pending",
          "method": "Card",
          "fees": [ { "name": "Sales Commision", "amount": 12 } ],
          "products": [ { "name": "Probe item", "unitPrice": 1200 } ],
          "createdDate": "2026-12-14T21:00:07.6194365+00:00",
          "createdBy": "echoed-key"
        }
        """;

    [Fact]
    public void Name_matches_the_fee_policy()
    {
        Assert.Equal(PagaFacilFeePolicy.Name, _provider.Name);
    }

    [Fact]
    public async Task Create_posts_the_method_and_products_with_the_api_key()
    {
        _http.RespondJson(CreatedCard);

        await _provider.CreateAsync(PaymentMethod.Card, [new Product("Probe item", 1200m)], Ct);

        var sent = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("/Order", sent.PathAndQuery);
        Assert.Equal(StubHttpClientFactory.ApiKey, sent.ApiKey);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal("Card", body.RootElement.GetProperty("method").GetString());
        var product = Assert.Single(body.RootElement.GetProperty("products").EnumerateArray());
        Assert.Equal("Probe item", product.GetProperty("name").GetString());
        Assert.Equal(1200d, product.GetProperty("unitPrice").GetDouble());
    }

    [Fact]
    public async Task Create_maps_the_response()
    {
        _http.RespondJson(CreatedCard);

        var order = await _provider.CreateAsync(PaymentMethod.Card, [new Product("Probe item", 1200m)], Ct);

        Assert.Equal("1a3a6a0b-61f5-491c-93f9-49f50d7ad26a", order.Id);
        Assert.Equal(PaymentMethod.Card, order.Method);
        Assert.Equal(ProviderOrderStatus.Pending, order.Status);
        Assert.Equal([new OrderFee("Sales Commision", 12.00m)], order.Fees);
        Assert.Empty(order.Taxes);
        Assert.Equal([new Product("Probe item", 1200m)], order.Products);
    }

    [Fact]
    public async Task Create_sends_Cash_as_Cash()
    {
        _http.RespondJson(CreatedCard.Replace("\"Card\"", "\"Cash\""));

        var order = await _provider.CreateAsync(PaymentMethod.Cash, [new Product("A", 10m)], Ct);

        Assert.Contains("\"Cash\"", _http.Requests[0].Body);
        Assert.Equal(PaymentMethod.Cash, order.Method);
    }

    [Fact]
    public async Task Create_refuses_Transfer_without_calling_the_provider()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            _provider.CreateAsync(PaymentMethod.Transfer, [new Product("A", 10m)], Ct));

        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Amounts_are_converted_to_decimal_and_rounded_to_two_decimals()
    {
        _http.RespondJson(CreatedCard
            .Replace("\"amount\": 12 }", "\"amount\": 22.500149999999998 }")
            .Replace("\"unitPrice\": 1200", "\"unitPrice\": 0.1"));

        var order = await _provider.CreateAsync(PaymentMethod.Card, [new Product("Probe item", 1200m)], Ct);

        Assert.Equal(22.50m, order.Fees[0].Amount);
        Assert.Equal(0.10m, order.Products[0].UnitPrice);
    }

    [Fact]
    public async Task Get_reads_the_order_by_id_and_maps_its_status()
    {
        _http.RespondJson(CreatedCard.Replace("\"Pending\"", "\"Paid\""));

        var order = await _provider.GetAsync("1a3a6a0b-61f5-491c-93f9-49f50d7ad26a", Ct);

        Assert.Equal("/Order/1a3a6a0b-61f5-491c-93f9-49f50d7ad26a", _http.Requests[0].PathAndQuery);
        Assert.Equal(HttpMethod.Get, _http.Requests[0].Method);
        Assert.Equal(ProviderOrderStatus.Paid, order!.Status);
    }

    [Fact]
    public async Task Get_escapes_the_id()
    {
        _http.RespondJson(CreatedCard);

        await _provider.GetAsync("a/b?c", Ct);

        Assert.Equal("/Order/a%2Fb%3Fc", _http.Requests[0].PathAndQuery);
    }

    [Fact]
    public async Task Get_returns_null_on_404()
    {
        _http.RespondJson("{}", HttpStatusCode.NotFound);

        Assert.Null(await _provider.GetAsync("missing", Ct));
    }

    [Theory]
    [InlineData("Pending", ProviderOrderStatus.Pending)]
    [InlineData("Paid", ProviderOrderStatus.Paid)]
    [InlineData("Cancelled", ProviderOrderStatus.Cancelled)]
    public async Task List_maps_every_order_and_status(string providerStatus, ProviderOrderStatus expected)
    {
        _http.RespondJson($"[{CreatedCard.Replace("\"Pending\"", $"\"{providerStatus}\"")}]");

        var orders = await _provider.ListAsync(Ct);

        Assert.Equal("/Order", _http.Requests[0].PathAndQuery);
        Assert.Equal(expected, Assert.Single(orders).Status);
    }

    // Sin status, o con None (el valor por defecto del enum del proveedor), no sabemos si está pagada.
    // Leerlo como Pending dejaría Created una orden que quizás ya se pagó.
    [Theory]
    [InlineData("\"status\": \"Pending\",", "")]
    [InlineData("\"Pending\"", "\"None\"")]
    [InlineData("\"Pending\"", "null")]
    public async Task A_missing_or_None_status_is_an_unreadable_response(string from, string to)
    {
        _http.RespondJson(CreatedCard.Replace(from, to));

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => _provider.GetAsync("x", Ct));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task Pay_puts_to_pay_with_the_id_in_the_query()
    {
        await _provider.PayAsync("1a3a/6a0b", Ct);

        Assert.Equal(HttpMethod.Put, _http.Requests[0].Method);
        Assert.Equal("/pay?id=1a3a%2F6a0b", _http.Requests[0].PathAndQuery);
    }

    [Fact]
    public async Task Cancel_puts_to_cancel_with_the_id_in_the_query()
    {
        await _provider.CancelAsync("1a3a6a0b", Ct);

        Assert.Equal(HttpMethod.Put, _http.Requests[0].Method);
        Assert.Equal("/cancel?id=1a3a6a0b", _http.Requests[0].PathAndQuery);
    }
}
