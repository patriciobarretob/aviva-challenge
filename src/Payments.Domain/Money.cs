namespace Payments.Domain;

/// <summary>
/// Rounding rule for every money amount: 2 decimals, midpoint away from zero
/// (0.125 becomes 0.13, not 0.12 as banker's rounding would give).
/// </summary>
public static class Money
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
