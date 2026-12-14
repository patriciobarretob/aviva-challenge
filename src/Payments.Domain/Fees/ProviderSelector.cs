namespace Payments.Domain.Fees;

/// <summary>
/// Picks the provider with the lowest rounded fee among those that support the method.
/// Policies are compared in registration order and only a strictly lower fee replaces
/// the current best, so a tie goes to the first registered provider.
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
