using Payments.Domain;
using Payments.Domain.Fees;

namespace Payments.UnitTests.Domain;

public class CazaPagosFeePolicyTests
{
    private readonly CazaPagosFeePolicy _policy = new();

    [Fact]
    public void Provider_name_is_CazaPagos()
    {
        Assert.Equal("CazaPagos", _policy.ProviderName);
    }

    [Theory]
    [InlineData(PaymentMethod.Card, true)]
    [InlineData(PaymentMethod.Transfer, true)]
    [InlineData(PaymentMethod.Cash, false)]
    public void Supports_card_and_transfer_only(PaymentMethod method, bool expected)
    {
        Assert.Equal(expected, _policy.Supports(method));
    }

    // Tier upper bounds are inclusive: "between 0 and 1500" includes 1500
    // because the next tier says "greater than 1500".
    public static TheoryData<decimal, decimal> CardCases => new()
    {
        { 0.01m, 0.00m },     // 2%   -> 0.0002
        { 1500m, 30.00m },    // 2%
        { 1500.01m, 22.50m }, // 1.5% -> 22.50015
        { 5000m, 75.00m },    // 1.5%
        { 5000.01m, 25.00m }, // 0.5% -> 25.00005
        { 10000m, 50.00m },   // 0.5%
    };

    [Theory]
    [MemberData(nameof(CardCases))]
    public void Card_fee_follows_the_tiers(decimal amount, decimal expectedFee)
    {
        Assert.Equal(expectedFee, _policy.CalculateFee(amount, PaymentMethod.Card));
    }

    public static TheoryData<decimal, decimal> TransferCases => new()
    {
        { 0.01m, 5.00m },     // flat 5
        { 500m, 5.00m },      // flat 5
        { 500.01m, 12.50m },  // 2.5% -> 12.50025
        { 1000m, 25.00m },    // 2.5%
        { 1000.01m, 20.00m }, // 2%   -> 20.0002
        { 3421m, 68.42m },    // 2%
    };

    [Theory]
    [MemberData(nameof(TransferCases))]
    public void Transfer_fee_follows_the_tiers(decimal amount, decimal expectedFee)
    {
        Assert.Equal(expectedFee, _policy.CalculateFee(amount, PaymentMethod.Transfer));
    }

    [Fact]
    public void Card_tiers_are_not_monotonic_at_the_edge()
    {
        // Expected from the brief's table: one cent more crosses into a cheaper rate.
        var atEdge = _policy.CalculateFee(1500m, PaymentMethod.Card);
        var justAbove = _policy.CalculateFee(1500.01m, PaymentMethod.Card);

        Assert.True(atEdge > justAbove);
    }

    [Fact]
    public void Unsupported_method_throws()
    {
        Assert.Throws<NotSupportedException>(() => _policy.CalculateFee(100m, PaymentMethod.Cash));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_amount_throws(int amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _policy.CalculateFee(amount, PaymentMethod.Card));
    }
}
