using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.Application.Providers;

/// <summary>Una orden tal como la reporta un proveedor, ya traducida a nuestros tipos por su adapter.</summary>
public sealed record ProviderOrder(
    string Id,
    PaymentMethod Method,
    ProviderOrderStatus Status,
    IReadOnlyList<Product> Products,
    IReadOnlyList<OrderFee> Fees,
    IReadOnlyList<OrderTax> Taxes);
