using Payments.Domain.Orders;

namespace Payments.Application.Orders;

/// <summary>
/// Resultado de leer el detalle de una orden. Stale es true cuando el proveedor no respondió
/// y se devuelve el dato local sin verificar.
/// </summary>
public sealed record OrderView(Order Order, bool Stale);
