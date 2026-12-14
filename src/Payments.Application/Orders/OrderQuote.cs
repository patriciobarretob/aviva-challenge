using Payments.Domain.Fees;

namespace Payments.Application.Orders;

/// <summary>Cotización previa: el monto y los proveedores que soportan el método, del más barato al más caro.</summary>
public sealed record OrderQuote(decimal Amount, IReadOnlyList<ProviderQuote> Ranking);
