namespace Payments.Domain;

/// <summary>
/// Our own payment methods. Each provider adapter maps them to its contract
/// (for example Card is "CreditCard" at CazaPagos).
/// </summary>
public enum PaymentMethod
{
    Cash,
    Card,
    Transfer,
}
