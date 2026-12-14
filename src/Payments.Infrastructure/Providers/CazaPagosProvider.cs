using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;

namespace Payments.Infrastructure.Providers;

/// <summary>Fees e impuestos que cotiza CazaPagos, ya redondeados.</summary>
public sealed record CazaPagosQuote(IReadOnlyList<OrderFee> Fees, IReadOnlyList<OrderTax> Taxes);

/// <summary>
/// Adapter de CazaPagos. Traduce su contrato (Card se llama CreditCard, fees con "title", taxes,
/// rutas /payment y /cancellation) a nuestros tipos. createdBy y amount se ignoran a propósito.
/// </summary>
public sealed class CazaPagosProvider(IHttpClientFactory factory) : IPaymentProvider
{
    private readonly ProviderHttpClient _http = new(factory, CazaPagosFeePolicy.Name);

    public string Name => CazaPagosFeePolicy.Name;

    public async Task<ProviderOrder> CreateAsync(PaymentMethod method, IReadOnlyList<Product> products, CancellationToken ct) =>
        await _http.SendAsync<OrderDto, ProviderOrder>(HttpMethod.Post, "Order", Request(method, products), Map, ct);

    public async Task<ProviderOrder?> GetAsync(string providerOrderId, CancellationToken ct)
    {
        return await _http.SendOrNullOn404Async<OrderDto, ProviderOrder>(
            HttpMethod.Get, $"Order/{Uri.EscapeDataString(providerOrderId)}", Map, ct);
    }

    public async Task<IReadOnlyList<ProviderOrder>> ListAsync(CancellationToken ct) =>
        await _http.SendAsync<List<OrderDto>, IReadOnlyList<ProviderOrder>>(
            HttpMethod.Get, "Order", body: null, dtos => dtos.Select(Map).ToList(), ct);

    public Task PayAsync(string providerOrderId, CancellationToken ct) =>
        _http.SendAsync(HttpMethod.Put, $"payment?id={Uri.EscapeDataString(providerOrderId)}", ct);

    public Task CancelAsync(string providerOrderId, CancellationToken ct) =>
        _http.SendAsync(HttpMethod.Put, $"cancellation?id={Uri.EscapeDataString(providerOrderId)}", ct);

    /// <summary>
    /// Cotización del proveedor. No es parte de IPaymentProvider ni decide nada: solo la usa un
    /// test opt-in para comparar contra CazaPagosFeePolicy.
    /// </summary>
    public Task<CazaPagosQuote> QuoteAsync(PaymentMethod method, IReadOnlyList<Product> products, CancellationToken ct) =>
        _http.SendAsync<QuoteDto, CazaPagosQuote>(
            HttpMethod.Post, "Order/Quote", Request(method, products), dto => new CazaPagosQuote(Fees(dto.Fees), Taxes(dto.Taxes)), ct);

    private static CreateRequest Request(PaymentMethod method, IReadOnlyList<Product> products) => new(
        method switch
        {
            PaymentMethod.Card => Method.CreditCard,
            PaymentMethod.Transfer => Method.Transfer,
            _ => throw new NotSupportedException($"CazaPagos does not support {method}."),
        },
        products.Select(p => new ProductDto(p.Name, ProviderMoney.ToDouble(p.UnitPrice))).ToList());

    private static ProviderOrder Map(OrderDto dto) => new(
        dto.OrderId ?? throw new System.Text.Json.JsonException("orderId is missing."),
        dto.Method switch
        {
            Method.CreditCard => PaymentMethod.Card,
            Method.Transfer => PaymentMethod.Transfer,
            _ => throw new System.Text.Json.JsonException($"Unexpected method {dto.Method}."),
        },
        ProviderStatus.Map(dto.Status),
        (dto.Products ?? []).Select(p => new Product(p.Name ?? string.Empty, ProviderMoney.ToDecimal(p.UnitPrice))).ToList(),
        Fees(dto.Fees),
        Taxes(dto.Taxes));

    private static List<OrderFee> Fees(List<FeeDto>? fees) =>
        (fees ?? []).Select(f => new OrderFee(f.Title ?? string.Empty, ProviderMoney.ToDecimal(f.Amount))).ToList();

    private static List<OrderTax> Taxes(List<TaxDto>? taxes) =>
        (taxes ?? []).Select(t => new OrderTax(t.Tax ?? string.Empty, ProviderMoney.ToDecimal(t.Amount))).ToList();

    // Contrato de CazaPagos (swagger). Los montos son double; se convierten en Map.
    private enum Method { None, CreditCard, Transfer }

    private sealed record CreateRequest(Method Method, List<ProductDto> Products);

    private sealed record ProductDto(string? Name, double UnitPrice);

    private sealed record FeeDto(string? Title, double Amount);

    private sealed record TaxDto(string? Tax, double Amount);

    private sealed record OrderDto(
        string? OrderId, ProviderStatus.Dto? Status, Method Method, List<FeeDto>? Fees, List<TaxDto>? Taxes, List<ProductDto>? Products);

    private sealed record QuoteDto(List<FeeDto>? Fees, List<TaxDto>? Taxes);
}
