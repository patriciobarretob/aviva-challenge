using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;

namespace Payments.Infrastructure.Providers;

/// <summary>
/// Adapter de PagaFacil. Traduce su contrato (métodos Cash/Card, fees con "name", rutas /pay y
/// /cancel) a nuestros tipos. createdBy y amount de la respuesta se ignoran a propósito.
/// </summary>
public sealed class PagaFacilProvider(IHttpClientFactory factory) : IPaymentProvider
{
    private readonly ProviderHttpClient _http = new(factory, PagaFacilFeePolicy.Name);

    public string Name => PagaFacilFeePolicy.Name;

    public async Task<ProviderOrder> CreateAsync(PaymentMethod method, IReadOnlyList<Product> products, CancellationToken ct)
    {
        var body = new CreateRequest(ToProvider(method), products.Select(p => new ProductDto(p.Name, ProviderMoney.ToDouble(p.UnitPrice))).ToList());
        return await _http.SendAsync<OrderDto, ProviderOrder>(HttpMethod.Post, "Order", body, Map, ct);
    }

    public async Task<ProviderOrder?> GetAsync(string providerOrderId, CancellationToken ct)
    {
        return await _http.SendOrNullOn404Async<OrderDto, ProviderOrder>(
            HttpMethod.Get, $"Order/{Uri.EscapeDataString(providerOrderId)}", Map, ct);
    }

    public async Task<IReadOnlyList<ProviderOrder>> ListAsync(CancellationToken ct) =>
        await _http.SendAsync<List<OrderDto>, IReadOnlyList<ProviderOrder>>(
            HttpMethod.Get, "Order", body: null, dtos => dtos.Select(Map).ToList(), ct);

    public Task PayAsync(string providerOrderId, CancellationToken ct) =>
        _http.SendAsync(HttpMethod.Put, $"pay?id={Uri.EscapeDataString(providerOrderId)}", ct);

    public Task CancelAsync(string providerOrderId, CancellationToken ct) =>
        _http.SendAsync(HttpMethod.Put, $"cancel?id={Uri.EscapeDataString(providerOrderId)}", ct);

    private static Method ToProvider(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => Method.Cash,
        PaymentMethod.Card => Method.Card,
        _ => throw new NotSupportedException($"PagaFacil does not support {method}."),
    };

    private static ProviderOrder Map(OrderDto dto) => new(
        dto.OrderId ?? throw new System.Text.Json.JsonException("orderId is missing."),
        dto.Method switch
        {
            Method.Cash => PaymentMethod.Cash,
            Method.Card => PaymentMethod.Card,
            _ => throw new System.Text.Json.JsonException($"Unexpected method {dto.Method}."),
        },
        ProviderStatus.Map(dto.Status),
        (dto.Products ?? []).Select(p => new Product(p.Name ?? string.Empty, ProviderMoney.ToDecimal(p.UnitPrice))).ToList(),
        (dto.Fees ?? []).Select(f => new OrderFee(f.Name ?? string.Empty, ProviderMoney.ToDecimal(f.Amount))).ToList(),
        []);

    // Contrato de PagaFacil (swagger). Los montos son double; se convierten en Map.
    private enum Method { None, Cash, Card, Transfer }

    private sealed record CreateRequest(Method Method, List<ProductDto> Products);

    private sealed record ProductDto(string? Name, double UnitPrice);

    private sealed record FeeDto(string? Name, double Amount);

    private sealed record OrderDto(string? OrderId, ProviderStatus.Dto? Status, Method Method, List<FeeDto>? Fees, List<ProductDto>? Products);
}
