namespace Payments.Domain.Orders;

/// <summary>Por qué una orden terminó en Failed. La API lo usa para elegir el código HTTP y la UI para mostrarlo.</summary>
public enum OrderFailureReason
{
    /// <summary>El proveedor rechazó el create con un 4xx.</summary>
    ProviderRejected,

    /// <summary>La request no llegó a ningún proveedor (circuito abierto, conexión rechazada).</summary>
    NoProviderReached,

    /// <summary>La reconciliación no encontró la orden en el proveedor: nunca se creó.</summary>
    NotFoundAtProvider,
}
