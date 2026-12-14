using System.Net;
using System.Net.Http.Json;
using Payments.Application.Providers;
using Payments.UnitTests.Fakes;

namespace Payments.IntegrationTests;

public class OrderLifecycleTests : ApiTestBase
{
    private Task<HttpResponseMessage> PostAsync(string url) => Client.PostAsync(url, content: null, Ct);

    [Fact]
    public async Task Pay_returns_200_Paid()
    {
        var order = await CreateOrderAsync("Cash", 100m);

        var response = await PostAsync($"/api/orders/{order.OrderId}/pay");
        var paid = await response.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Paid", paid!.Status);
    }

    [Fact]
    public async Task Cancelling_a_paid_order_is_409()
    {
        var order = await CreateOrderAsync("Cash", 100m);
        await PostAsync($"/api/orders/{order.OrderId}/pay");

        var response = await PostAsync($"/api/orders/{order.OrderId}/cancel");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, Factory.PagaFacil.CancelCalls);
    }

    [Theory]
    [InlineData("/api/orders/999")]
    public async Task Unknown_order_is_404(string url)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(url, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"{url}/pay")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync($"{url}/cancel")).StatusCode);
    }

    [Fact]
    public async Task Cancel_with_the_provider_down_is_503_and_the_order_stays_Created_until_a_retry()
    {
        var order = await CreateOrderAsync("Transfer", 100m);
        Factory.CazaPagos.Error = FakePaymentProvider.Unavailable("CazaPagos");

        var failed = await PostAsync($"/api/orders/{order.OrderId}/cancel");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);

        var whileDown = await GetOrderAsync(order.OrderId);
        Assert.Equal("Created", whileDown.Status);
        Assert.True(whileDown.Stale);

        Factory.CazaPagos.Error = null;
        var retried = await PostAsync($"/api/orders/{order.OrderId}/cancel");
        var cancelled = await retried.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        Assert.Equal("Cancelled", cancelled!.Status);
    }

    [Fact]
    public async Task List_works_with_the_providers_down()
    {
        await CreateOrderAsync("Cash", 100m);
        await CreateOrderAsync("Transfer", 100m);
        Factory.PagaFacil.Error = FakePaymentProvider.Unavailable("PagaFacil");
        Factory.CazaPagos.Error = FakePaymentProvider.Unavailable("CazaPagos");

        var list = await Client.GetFromJsonAsync<List<OrderDto>>("/api/orders", Ct);

        Assert.Equal(2, list!.Count);
        Assert.All(list, o => Assert.Null(o.Stale));
    }

    [Fact]
    public async Task Detail_refreshes_the_status_from_the_provider()
    {
        var order = await CreateOrderAsync("Cash", 100m);
        Factory.PagaFacil.SetStatus(order.ProviderOrderId!, ProviderOrderStatus.Paid);

        var detail = await GetOrderAsync(order.OrderId);

        Assert.Equal("Paid", detail.Status);
        Assert.False(detail.Stale);
    }
}
