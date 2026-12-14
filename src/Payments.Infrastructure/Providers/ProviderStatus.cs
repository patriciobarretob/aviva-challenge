using System.Text.Json;
using Payments.Application.Providers;

namespace Payments.Infrastructure.Providers;

/// <summary>El enum de estado es igual en los dos proveedores.</summary>
internal static class ProviderStatus
{
    public enum Dto { None, Pending, Paid, Cancelled }

    /// <summary>
    /// Un status ausente o None hace la respuesta ilegible. None es el valor por defecto del enum del
    /// proveedor (lo que sale si nunca se asignó) y el probe nunca lo mostró: las órdenes nuevas llegan
    /// como Pending. Leerlo como Pending podría dejar Created una orden que ya se pagó; así, en cambio,
    /// el detalle sale stale y un create queda Unknown.
    /// </summary>
    public static ProviderOrderStatus Map(Dto? status) => status switch
    {
        Dto.Pending => ProviderOrderStatus.Pending,
        Dto.Paid => ProviderOrderStatus.Paid,
        Dto.Cancelled => ProviderOrderStatus.Cancelled,
        null => throw new JsonException("status is missing."),
        _ => throw new JsonException($"Unexpected status {status}."),
    };
}
