using Payments.Domain;

namespace Payments.UnitTests.Domain;

public class MoneyTests
{
    public static TheoryData<decimal, decimal> RoundingCases => new()
    {
        { 1.004m, 1.00m },
        { 1.005m, 1.01m },  // midpoint goes away from zero
        { 0.125m, 0.13m },  // banker's rounding would give 0.12
        { 2.675m, 2.68m },
        { 15m, 15.00m },
    };

    [Theory]
    [MemberData(nameof(RoundingCases))]
    public void Round_uses_two_decimals_and_midpoint_away_from_zero(decimal value, decimal expected)
    {
        Assert.Equal(expected, Money.Round(value));
    }
}
