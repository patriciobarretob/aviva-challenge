namespace Payments.Domain.Fees;

/// <summary>
/// Fee rules of one provider. Used only to choose the provider; the fees stored
/// on the order are the ones the provider returns.
/// </summary>
public interface IFeePolicy
{
    string ProviderName { get; }

    bool Supports(PaymentMethod method);

    /// <summary>Fee for a positive amount, already rounded with <see cref="Money.Round"/>.</summary>
    decimal CalculateFee(decimal amount, PaymentMethod method);
}
