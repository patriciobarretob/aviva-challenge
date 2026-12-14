using System.ComponentModel.DataAnnotations;
using Payments.Domain;

namespace Payments.Api.Contracts;

/// <summary>Body de POST /api/orders. Sigue el payload propuesto en el brief.</summary>
public sealed class CreateOrderRequest
{
    // Nullable a propósito: si fuera PaymentMethod, un campo ausente llegaría como Cash (el valor 0
    // del enum) en silencio. Con [Required] un paymentMode ausente es 400.
    [Required]
    public PaymentMethod? PaymentMode { get; init; }

    [Required]
    public List<ProductRequest?>? Products { get; init; }
}

public sealed class ProductRequest
{
    public string? Name { get; init; }

    public decimal UnitPrice { get; init; }
}
