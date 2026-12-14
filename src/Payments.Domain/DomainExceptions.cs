using Payments.Domain.Orders;

namespace Payments.Domain;

/// <summary>Base type for business rule violations. The API maps each subtype to an HTTP status.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>The order request itself is invalid (no products, bad prices, amount not positive). Maps to 400.</summary>
public sealed class InvalidOrderException(string message) : DomainException(message);

/// <summary>No registered provider supports the payment method. Maps to 422.</summary>
public sealed class NoProviderForMethodException(PaymentMethod method)
    : DomainException($"No provider supports payment method {method}.")
{
    public PaymentMethod Method { get; } = method;
}

/// <summary>The order cannot go through the requested transition from its current status. Maps to 409.</summary>
public sealed class InvalidTransitionException(OrderStatus from, string action)
    : DomainException($"Cannot {action} an order in status {from}.")
{
    public OrderStatus From { get; } = from;
}
