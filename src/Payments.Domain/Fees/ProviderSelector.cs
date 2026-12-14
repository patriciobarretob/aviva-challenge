namespace Payments.Domain.Fees;

/// <summary>
/// Ordena los proveedores que soportan el método por comisión redondeada, de menor a mayor.
/// OrderBy de LINQ es estable: en un empate se respeta el orden de registro, así que lo gana
/// el primer proveedor registrado. El ranking completo sirve para el fallback.
/// </summary>
public sealed class ProviderSelector(IEnumerable<IFeePolicy> policies)
{
    private readonly IReadOnlyList<IFeePolicy> _policies = policies.ToList();

    public IReadOnlyList<ProviderQuote> RankByFee(decimal amount, PaymentMethod method)
    {
        if (amount <= 0)
        {
            throw new InvalidOrderException("Amount must be greater than zero.");
        }

        var ranking = _policies
            .Where(p => p.Supports(method))
            .Select(p => new ProviderQuote(p.ProviderName, p.CalculateFee(amount, method)))
            .OrderBy(q => q.Fee)
            .ToList();

        return ranking.Count > 0 ? ranking : throw new NoProviderForMethodException(method);
    }

    public ProviderQuote SelectCheapest(decimal amount, PaymentMethod method) => RankByFee(amount, method)[0];
}
