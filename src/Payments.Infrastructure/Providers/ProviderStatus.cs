using Payments.Application.Providers;

namespace Payments.Infrastructure.Providers;

/// <summary>El enum de estado es igual en los dos proveedores.</summary>
internal static class ProviderStatus
{
    public enum Dto { None, Pending, Paid, Cancelled }

    // Una orden nueva llega como Pending. None no apareció en el probe; se lee como Pending (sin pagar ni cancelar).
    public static ProviderOrderStatus Map(Dto status) => status switch
    {
        Dto.Paid => ProviderOrderStatus.Paid,
        Dto.Cancelled => ProviderOrderStatus.Cancelled,
        _ => ProviderOrderStatus.Pending,
    };
}
