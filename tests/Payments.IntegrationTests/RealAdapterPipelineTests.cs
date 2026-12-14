using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Payments.IntegrationTests;

/// <summary>
/// La API completa con los adapters y el pipeline de resiliencia reales; solo el HTTP de los
/// proveedores es falso. Verifica que DI, pipeline y adapters funcionan juntos. La lógica de
/// cada caso ya está cubierta con proveedores fake en el resto de la suite.
/// </summary>
public class RealAdapterPipelineTests() : ApiTestBase(realAdapters: true)
{
    private const string PagaFacilOrder = """
        { "orderId": "p-1", "status": "Pending", "method": "Cash",
          "fees": [ { "name": "Sales Commision", "amount": 15 } ],
          "products": [ { "name": "Item 1", "unitPrice": 100 } ] }
        """;

    private const string CazaPagosOrder = """
        { "orderId": "c-1", "status": "Pending", "method": "Transfer",
          "fees": [ { "title": "Sales Commision", "amount": 5 } ],
          "taxes": [ { "tax": "IVA", "amount": 15.75 } ],
          "products": [ { "name": "Item 1", "unitPrice": 100 } ] }
        """;

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Create_goes_through_the_real_adapter_with_the_api_key()
    {
        Factory.PagaFacilHttp.RespondJson(PagaFacilOrder);

        var response = await PostOrderAsync(Body("Cash", 100m));
        var order = await response.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("p-1", order!.ProviderOrderId);
        Assert.Equal([new LineDto("Sales Commision", 15.00m)], order.Fees);
        var sent = Assert.Single(Factory.PagaFacilHttp.Requests);
        Assert.Equal("/Order", sent.PathAndQuery);
        Assert.Equal("test-key", sent.ApiKey);
    }

    [Fact]
    public async Task Create_that_times_out_is_202_Unknown_and_the_detail_reconciles_it()
    {
        Factory.PagaFacilHttp.Respond = async (request, ct) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                await Task.Delay(Timeout.Infinite, ct); // más que el timeout por intento
            }

            return Json($"[{PagaFacilOrder}]");
        };

        var response = await PostOrderAsync(Body("Cash", 100m));
        var order = await response.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Unknown", order!.Status);
        Assert.Single(Factory.PagaFacilHttp.Requests, r => r.Method == HttpMethod.Post);

        var detail = await GetOrderAsync(order.OrderId);
        Assert.Equal("Created", detail.Status);
        Assert.Equal("p-1", detail.ProviderOrderId);
    }

    [Fact]
    public async Task Cancel_with_the_provider_down_is_retried_then_503_and_the_order_stays_Created()
    {
        Factory.CazaPagosHttp.Respond = (request, _) => Task.FromResult(request.Method == HttpMethod.Put
            ? Json("{}", HttpStatusCode.ServiceUnavailable)
            : Json(CazaPagosOrder));
        var order = await CreateOrderAsync("Transfer", 100m);

        var response = await Client.PostAsync($"/api/orders/{order.OrderId}/cancel", content: null, Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(3, Factory.CazaPagosHttp.Requests.Count(r => r.Method == HttpMethod.Put));
        var list = await Client.GetFromJsonAsync<List<OrderDto>>("/api/orders", Ct);
        Assert.Equal("Created", Assert.Single(list!).Status);
    }

    [Fact]
    public async Task List_does_not_call_the_providers()
    {
        Factory.PagaFacilHttp.RespondJson(PagaFacilOrder);
        await CreateOrderAsync("Cash", 100m);
        Factory.PagaFacilHttp.RespondJson("{}", HttpStatusCode.ServiceUnavailable);
        var callsBefore = Factory.PagaFacilHttp.Requests.Count;

        var list = await Client.GetFromJsonAsync<List<OrderDto>>("/api/orders", Ct);

        Assert.Single(list!);
        Assert.Equal(callsBefore, Factory.PagaFacilHttp.Requests.Count);
    }
}
