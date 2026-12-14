using System.Collections.ObjectModel;

namespace Payments.Domain.Orders;

/// <summary>
/// A payment order and its state machine:
/// Creating -> Created | Failed | Unknown, Unknown -> Created | Failed,
/// Created -> Paid | Cancelled. Paid, Cancelled and Failed are terminal.
/// Pay and Cancel are only called after the provider confirmed them.
/// Not thread safe: the repository serializes changes to one order.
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

    /// <summary>Sum of product unit prices. Fees and taxes are listed separately.</summary>
    public decimal Amount { get; }

    public string ProviderName { get; }
    public DateTimeOffset CreatedAt { get; }
    public OrderStatus Status { get; private set; }
    public string? ProviderOrderId { get; private set; }

    /// <summary>Fees as returned by the provider.</summary>
    public IReadOnlyList<OrderFee> Fees { get; private set; } = ReadOnlyCollection<OrderFee>.Empty;

    /// <summary>Taxes as returned by the provider (only CazaPagos sends them).</summary>
    public IReadOnlyList<OrderTax> Taxes { get; private set; } = ReadOnlyCollection<OrderTax>.Empty;

    /// <summary>
    /// Validates the products and returns the rounded order amount. Used before choosing
    /// the provider, since the choice depends on the amount.
    /// </summary>
    public static decimal CalculateAmount(IReadOnlyCollection<Product> products)
    {
        // Products come from user input, so null is checked even though the type says non-null.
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

    public void MarkUnknown()
    {
        EnsureStatus("mark as unknown", OrderStatus.Creating);
        Status = OrderStatus.Unknown;
    }

    public void MarkFailed()
    {
        EnsureStatus("mark as failed", OrderStatus.Creating, OrderStatus.Unknown);
        Status = OrderStatus.Failed;
    }

    /// <summary>Throws if the order cannot be paid. A Paid order passes (paying again is a no-op).</summary>
    public void EnsureCanPay() => EnsureStatus("pay", OrderStatus.Created, OrderStatus.Paid);

    /// <summary>Throws if the order cannot be cancelled. A Cancelled order passes (cancelling again is a no-op).</summary>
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
    /// Copies the items so later changes to the caller's collection do not leak in, and wraps
    /// the copy so it cannot be changed through a cast either (a plain array behind
    /// IReadOnlyList could be cast to IList and modified, leaving Amount out of date).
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
