namespace Payments.Domain.Fees;

public sealed class PagaFacilFeePolicy : IFeePolicy
{
    public const string Name = "PagaFacil";

    private const decimal CashFlatFee = 15m;
    private const decimal CardRate = 0.01m;

    public string ProviderName => Name;

    public bool Supports(PaymentMethod method) => method is PaymentMethod.Cash or PaymentMethod.Card;

    public decimal CalculateFee(decimal amount, PaymentMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        var fee = method switch
        {
            PaymentMethod.Cash => CashFlatFee,
            PaymentMethod.Card => amount * CardRate,
            _ => throw new NotSupportedException($"{Name} does not support {method}."),
        };

        return Money.Round(fee);
    }
}
