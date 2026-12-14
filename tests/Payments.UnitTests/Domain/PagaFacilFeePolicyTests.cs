using Payments.Domain;
using Payments.Domain.Fees;

namespace Payments.UnitTests.Domain;

public class PagaFacilFeePolicyTests
{
    private readonly PagaFacilFeePolicy _policy = new();

    [Fact]
    public void Provider_name_is_PagaFacil()
    {
        Assert.Equal("PagaFacil", _policy.ProviderName);
    }

    [Theory]
    [InlineData(PaymentMethod.Cash, true)]
    [InlineData(PaymentMethod.Card, true)]
    [InlineData(PaymentMethod.Transfer, false)]
    public void Supports_cash_and_card_only(PaymentMethod method, bool expected)
    {
        Assert.Equal(expected, _policy.Supports(method));
    }

    public static TheoryData<decimal> AnyAmount => new() { 0.01m, 3421m, 100000m };

    [Theory]
    [MemberData(nameof(AnyAmount))]
    public void Cash_is_a_flat_15(decimal amount)
    {
        Assert.Equal(15.00m, _policy.CalculateFee(amount, PaymentMethod.Cash));
    }

    public static TheoryData<decimal, decimal> CardCases => new()
    {
        { 0.01m, 0.00m },     // 0.0001
        { 0.50m, 0.01m },     // 0.005, el punto medio se aleja de cero
        { 1500m, 15.00m },
        { 5000m, 50.00m },
        { 5000.01m, 50.00m }, // 50.0001
        { 10000m, 100.00m },
    };

    [Theory]
    [MemberData(nameof(CardCases))]
    public void Card_is_one_percent_rounded(decimal amount, decimal expectedFee)
    {
        Assert.Equal(expectedFee, _policy.CalculateFee(amount, PaymentMethod.Card));
    }

    [Fact]
    public void Unsupported_method_throws()
    {
        Assert.Throws<NotSupportedException>(() => _policy.CalculateFee(100m, PaymentMethod.Transfer));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_amount_throws(int amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _policy.CalculateFee(amount, PaymentMethod.Cash));
    }
}
