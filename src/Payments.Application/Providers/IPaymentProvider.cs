using Payments.Domain;

namespace Payments.Application.Providers;

/// <summary>
/// Punto de extensión para un proveedor de pagos. Un proveedor nuevo es una clase que implementa
/// esta interfaz, su IFeePolicy y su registro en DI; el resto del sistema no cambia.
/// Los errores se reportan con <see cref="ProviderRejectedException"/> (el proveedor dijo que no)
/// o <see cref="ProviderUnavailableException"/> (no hubo respuesta clara).
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Debe coincidir con el ProviderName de su IFeePolicy.</summary>
    string Name { get; }

    Task<ProviderOrder> CreateAsync(PaymentMethod method, IReadOnlyList<Product> products, CancellationToken ct);

    /// <summary>Devuelve null si el proveedor no conoce ese id.</summary>
    Task<ProviderOrder?> GetAsync(string providerOrderId, CancellationToken ct);

    Task<IReadOnlyList<ProviderOrder>> ListAsync(CancellationToken ct);

    Task PayAsync(string providerOrderId, CancellationToken ct);

    Task CancelAsync(string providerOrderId, CancellationToken ct);
}
