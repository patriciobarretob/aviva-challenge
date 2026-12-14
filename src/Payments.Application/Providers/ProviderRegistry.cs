using Payments.Domain.Fees;

namespace Payments.Application.Providers;

/// <summary>
/// Une cada política de comisión con su proveedor por nombre. Valida al arrancar que cada
/// política tenga su proveedor y al revés, para que un registro incompleto falle de inmediato
/// y no en la primera orden.
/// </summary>
public sealed class ProviderRegistry
{
    private readonly Dictionary<string, IPaymentProvider> _providers = new();

    public ProviderRegistry(IEnumerable<IFeePolicy> feePolicies, IEnumerable<IPaymentProvider> providers)
    {
        foreach (var provider in providers)
        {
            if (!_providers.TryAdd(provider.Name, provider))
            {
                throw new InvalidOperationException($"Payment provider '{provider.Name}' is registered twice.");
            }
        }

        var policyNames = feePolicies.Select(p => p.ProviderName).ToHashSet();

        var withoutProvider = policyNames.Where(n => !_providers.ContainsKey(n)).ToList();
        if (withoutProvider.Count > 0)
        {
            throw new InvalidOperationException($"Fee policies without a payment provider: {string.Join(", ", withoutProvider)}.");
        }

        var withoutPolicy = _providers.Keys.Where(n => !policyNames.Contains(n)).ToList();
        if (withoutPolicy.Count > 0)
        {
            throw new InvalidOperationException($"Payment providers without a fee policy: {string.Join(", ", withoutPolicy)}.");
        }
    }

    public IPaymentProvider Get(string name) =>
        _providers.TryGetValue(name, out var provider)
            ? provider
            : throw new KeyNotFoundException($"No payment provider named '{name}'.");
}
