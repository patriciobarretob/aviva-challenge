namespace Payments.Application.Providers;

/// <summary>Estado de una orden del lado del proveedor. El adapter traduce el "None" del proveedor a Pending.</summary>
public enum ProviderOrderStatus
{
    Pending,
    Paid,
    Cancelled,
}
