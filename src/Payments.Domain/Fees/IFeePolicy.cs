namespace Payments.Domain.Fees;

/// <summary>
/// Reglas de comisión de un proveedor. Solo se usan para elegir proveedor; las comisiones
/// que se guardan en la orden son las que devuelve el proveedor.
/// </summary>
public interface IFeePolicy
{
    string ProviderName { get; }

    bool Supports(PaymentMethod method);

    /// <summary>Comisión para un monto positivo, ya redondeada con <see cref="Money.Round"/>.</summary>
    decimal CalculateFee(decimal amount, PaymentMethod method);
}
