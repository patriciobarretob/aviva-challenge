namespace Payments.Domain;

/// <summary>
/// Métodos de pago propios. Cada adapter de proveedor los traduce a su contrato
/// (por ejemplo, Card es "CreditCard" en CazaPagos).
/// </summary>
public enum PaymentMethod
{
    Cash,
    Card,
    Transfer,
}
