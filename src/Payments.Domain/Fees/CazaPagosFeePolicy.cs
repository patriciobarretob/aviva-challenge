namespace Payments.Domain.Fees;

/// <summary>
/// Tier upper bounds are inclusive: "between 0 and 1500" includes 1500 because the
/// next tier says "greater than 1500". Same reading for 500, 1000 and 5000.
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
