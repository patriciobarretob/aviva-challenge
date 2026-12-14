namespace Payments.Domain.Orders;

public enum OrderStatus
{
    /// <summary>Guardada localmente, con la llamada al proveedor en curso.</summary>
    Creating,

    /// <summary>El proveedor confirmó la orden.</summary>
    Created,

    Paid,
    Cancelled,

    /// <summary>El proveedor rechazó la orden, o la reconciliación encontró que nunca se creó.</summary>
    Failed,

    /// <summary>La llamada de creación terminó sin una respuesta clara. Se resuelve con la reconciliación.</summary>
    Unknown,
}
