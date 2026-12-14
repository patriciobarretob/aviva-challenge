using Payments.Domain.Orders;

namespace Payments.Domain;

/// <summary>Tipo base para violaciones de reglas de negocio. La API traduce cada subtipo a un código HTTP.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>La solicitud de orden es inválida (sin productos, precios incorrectos, monto no positivo). Se traduce a 400.</summary>
public sealed class InvalidOrderException(string message) : DomainException(message);

/// <summary>Ningún proveedor registrado soporta el método de pago. Se traduce a 422.</summary>
public sealed class NoProviderForMethodException(PaymentMethod method)
    : DomainException($"No provider supports payment method {method}.")
{
    public PaymentMethod Method { get; } = method;
}

/// <summary>La orden no puede hacer la transición pedida desde su estado actual. Se traduce a 409.</summary>
public sealed class InvalidTransitionException(OrderStatus from, string action)
    : DomainException($"Cannot {action} an order in status {from}.")
{
    public OrderStatus From { get; } = from;
}
