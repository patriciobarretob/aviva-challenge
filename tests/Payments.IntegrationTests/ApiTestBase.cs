using System.Net.Http.Json;

namespace Payments.IntegrationTests;

public sealed record LineDto(string Name, decimal Amount);

public sealed record OrderDto(
    int OrderId,
    string Status,
    string PaymentMode,
    decimal Amount,
    string Provider,
    string? ProviderOrderId,
    List<LineDto> Fees,
    List<LineDto> Taxes,
    string? FailureReason,
    bool? Stale);

public abstract class ApiTestBase : IAsyncDisposable
{
    protected ApiTestBase(bool onlyPagaFacil = false, bool realAdapters = false)
    {
        Factory = new PaymentsApiFactory(onlyPagaFacil, realAdapters: realAdapters);
        Client = Factory.CreateClient();
    }

    protected PaymentsApiFactory Factory { get; }
    protected HttpClient Client { get; }
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static object Body(string paymentMode, params decimal[] prices) => new
    {
        paymentMode,
        products = prices.Select((p, i) => new { name = $"Item {i + 1}", unitPrice = p }).ToArray(),
    };

    protected Task<HttpResponseMessage> PostOrderAsync(object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        return Client.SendAsync(request, Ct);
    }

    protected async Task<OrderDto> CreateOrderAsync(string paymentMode, params decimal[] prices)
    {
        var response = await PostOrderAsync(Body(paymentMode, prices));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderDto>(Ct))!;
    }

    protected async Task<OrderDto> GetOrderAsync(int id) =>
        (await Client.GetFromJsonAsync<OrderDto>($"/api/orders/{id}", Ct))!;

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
