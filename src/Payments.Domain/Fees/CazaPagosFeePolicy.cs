namespace Payments.Domain.Fees;

/// <summary>
/// El límite superior de cada tramo es inclusivo: "entre 0 y 1500" incluye 1500 porque el
/// siguiente tramo dice "mayor a 1500". Misma lectura para 500, 1000 y 5000.
/// </summary>
public sealed class CazaPagosFeePolicy : IFeePolicy
{
    public const string Name = "CazaPagos";

    public string ProviderName => Name;

    public bool Supports(PaymentMethod method) => method is PaymentMethod.Card or PaymentMethod.Transfer;

    public decimal CalculateFee(decimal amount, PaymentMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        var fee = method switch
        {
            PaymentMethod.Card => amount switch
            {
                <= 1500m => amount * 0.02m,
                <= 5000m => amount * 0.015m,
                _ => amount * 0.005m,
            },
            PaymentMethod.Transfer => amount switch
            {
                <= 500m => 5m,
                <= 1000m => amount * 0.025m,
                _ => amount * 0.02m,
            },
            _ => throw new NotSupportedException($"{Name} does not support {method}."),
        };

        return Money.Round(fee);
    }
}
