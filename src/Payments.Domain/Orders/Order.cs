using System.Collections.ObjectModel;

namespace Payments.Domain.Orders;

/// <summary>
/// Una orden de pago y su máquina de estados:
/// Creating -> Created | Failed | Unknown, Unknown -> Created | Failed,
/// Created -> Paid | Cancelled. Paid, Cancelled y Failed son terminales.
/// Pay y Cancel solo se llaman después de que el proveedor los confirmó.
/// No es thread safe: el repositorio serializa los cambios a una misma orden.
/// </summary>
public sealed class Order
{
    private Order(int id, PaymentMethod method, IReadOnlyList<Product> products, decimal amount,
        string providerName, DateTimeOffset createdAt)
    {
        Id = id;
        Method = method;
        Products = products;
        Amount = amount;
        ProviderName = providerName;
        CreatedAt = createdAt;
        Status = OrderStatus.Creating;
    }

    public int Id { get; }
    public PaymentMethod Method { get; }
    public IReadOnlyList<Product> Products { get; }

    /// <summary>Suma de los precios unitarios de los productos. Comisiones e impuestos van aparte.</summary>
    public decimal Amount { get; }

    public string ProviderName { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public OrderStatus Status { get; private set; }
    public string? ProviderOrderId { get; private set; }

    /// <summary>Comisiones tal como las devolvió el proveedor.</summary>
    public IReadOnlyList<OrderFee> Fees { get; private set; } = ReadOnlyCollection<OrderFee>.Empty;

    /// <summary>Impuestos tal como los devolvió el proveedor (solo CazaPagos los envía).</summary>
    public IReadOnlyList<OrderTax> Taxes { get; private set; } = ReadOnlyCollection<OrderTax>.Empty;

    /// <summary>
    /// Valida los productos y devuelve el monto redondeado de la orden. Se usa antes de elegir
    /// proveedor, porque la elección depende del monto.
    /// </summary>
    public static decimal CalculateAmount(IReadOnlyCollection<Product> products)
    {
        // Los productos vienen del usuario, así que se valida null aunque el tipo diga que no puede serlo.
        if (products is null || products.Count == 0)
        {
            throw new InvalidOrderException("An order needs at least one product.");
        }

        foreach (var product in products)
        {
            if (product is null)
            {
                throw new InvalidOrderException("The product list contains an empty entry.");
            }

            if (string.IsNullOrWhiteSpace(product.Name))
            {
                throw new InvalidOrderException("Every product needs a name.");
            }

            if (product.UnitPrice <= 0)
            {
                throw new InvalidOrderException($"Unit price of '{product.Name}' must be greater than zero.");
            }
        }

        var amount = Money.Round(products.Sum(p => p.UnitPrice));
        if (amount <= 0)
        {
            throw new InvalidOrderException("Order amount must be greater than zero.");
        }

        return amount;
    }

    public static Order Create(int id, PaymentMethod method, IReadOnlyList<Product> products,
        string providerName, DateTimeOffset createdAt)
    {
        var amount = CalculateAmount(products);
        return new Order(id, method, Snapshot(products), amount, providerName, createdAt);
    }

    public void MarkCreated(string providerOrderId, IReadOnlyList<OrderFee> fees, IReadOnlyList<OrderTax> taxes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerOrderId);
        ArgumentNullException.ThrowIfNull(fees);
        ArgumentNullException.ThrowIfNull(taxes);
        EnsureStatus("confirm creation of", OrderStatus.Creating, OrderStatus.Unknown);

        ProviderOrderId = providerOrderId;
        Fees = Snapshot(fees);
        Taxes = Snapshot(taxes);
        Status = OrderStatus.Created;
    }

    /// <summary>
    /// Cambia el proveedor elegido. Solo en Creating: lo usa el fallback cuando la request
    /// nunca llegó al proveedor anterior, así que ese proveedor seguro no tiene la orden.
    /// </summary>
    public void ReassignProvider(string providerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        EnsureStatus("reassign the provider of", OrderStatus.Creating);
        ProviderName = providerName;
    }

    public void MarkUnknown()
    {
        EnsureStatus("mark as unknown", OrderStatus.Creating);
        Status = OrderStatus.Unknown;
    }

    /// <summary>Solo tiene valor cuando la orden está en Failed.</summary>
    public OrderFailureReason? FailureReason { get; private set; }

    public void MarkFailed(OrderFailureReason reason)
    {
        EnsureStatus("mark as failed", OrderStatus.Creating, OrderStatus.Unknown);
        FailureReason = reason;
        Status = OrderStatus.Failed;
    }

    /// <summary>Lanza excepción si la orden no se puede pagar. Una orden Paid pasa (pagar de nuevo no hace nada).</summary>
    public void EnsureCanPay() => EnsureStatus("pay", OrderStatus.Created, OrderStatus.Paid);

    /// <summary>Lanza excepción si la orden no se puede cancelar. Una orden Cancelled pasa (cancelar de nuevo no hace nada).</summary>
    public void EnsureCanCancel() => EnsureStatus("cancel", OrderStatus.Created, OrderStatus.Cancelled);

    public void Pay()
    {
        EnsureCanPay();
        Status = OrderStatus.Paid;
    }

    public void Cancel()
    {
        EnsureCanCancel();
        Status = OrderStatus.Cancelled;
    }

    /// <summary>
    /// Copia los elementos para que cambios posteriores en la colección de quien llama no se filtren,
    /// y envuelve la copia para que tampoco se pueda modificar con un cast (un array detrás de
    /// IReadOnlyList se podía castear a IList y modificar, dejando Amount desactualizado).
    /// </summary>
    private static ReadOnlyCollection<T> Snapshot<T>(IEnumerable<T> items) => items.ToList().AsReadOnly();

    private void EnsureStatus(string action, params OrderStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new InvalidTransitionException(Status, action);
        }
    }
}
