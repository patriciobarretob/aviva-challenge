using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.Api.Contracts;

public sealed record MoneyLine(string Name, decimal Amount);

public sealed record ProductResponse(string Name, decimal UnitPrice);

/// <summary>
/// Una orden tal como la ve el cliente. Stale solo aparece en el detalle: true cuando el
/// proveedor no respondió y el estado es el local sin verificar.
/// </summary>
public sealed record OrderResponse(
    int OrderId,
    OrderStatus Status,
    PaymentMethod PaymentMode,
    decimal Amount,
    string Provider,
    string? ProviderOrderId,
    IReadOnlyList<MoneyLine> Fees,
    IReadOnlyList<MoneyLine> Taxes,
    IReadOnlyList<ProductResponse> Products,
    DateTimeOffset CreatedAt,
    OrderFailureReason? FailureReason,
    bool? Stale)
{
    public static OrderResponse From(Order order, bool? stale = null) => new(
        order.Id,
        order.Status,
        order.Method,
        order.Amount,
        order.ProviderName,
        order.ProviderOrderId,
        order.Fees.Select(f => new MoneyLine(f.Name, f.Amount)).ToList(),
        order.Taxes.Select(t => new MoneyLine(t.Name, t.Amount)).ToList(),
        order.Products.Select(p => new ProductResponse(p.Name, p.UnitPrice)).ToList(),
        order.CreatedAt,
        order.FailureReason,
        stale);
}
