namespace Payments.Domain.Fees;

/// <summary>
/// Elige el proveedor con la comisión redondeada más baja entre los que soportan el método.
/// Las políticas se comparan en orden de registro y solo una comisión estrictamente menor
/// reemplaza a la mejor actual, así que un empate lo gana el primer proveedor registrado.
/// </summary>
public sealed class ProviderSelector(IEnumerable<IFeePolicy> policies)
{
    private readonly IReadOnlyList<IFeePolicy> _policies = policies.ToList();

    public ProviderQuote SelectCheapest(decimal amount, PaymentMethod method)
    {
        if (amount <= 0)
        {
            throw new InvalidOrderException("Amount must be greater than zero.");
        }

        ProviderQuote? best = null;

        foreach (var policy in _policies)
        {
            if (!policy.Supports(method))
            {
                continue;
            }

            var fee = policy.CalculateFee(amount, method);
            if (best is null || fee < best.Fee)
            {
                best = new ProviderQuote(policy.ProviderName, fee);
            }
        }

        return best ?? throw new NoProviderForMethodException(method);
    }
}
