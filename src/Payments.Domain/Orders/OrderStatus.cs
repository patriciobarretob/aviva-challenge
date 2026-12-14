namespace Payments.Domain.Orders;

public enum OrderStatus
{
    /// <summary>Saved locally, provider call in flight.</summary>
    Creating,

    /// <summary>The provider confirmed the order.</summary>
    Created,

    Paid,
    Cancelled,

    /// <summary>The provider rejected the order, or reconciliation found it was never created.</summary>
    Failed,

    /// <summary>The create call ended without a clear answer. Resolved by reconciliation.</summary>
    Unknown,
}
