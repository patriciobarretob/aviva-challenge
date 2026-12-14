namespace Payments.Domain;

/// <summary>
/// Regla de redondeo para todo monto de dinero: 2 decimales, el punto medio se aleja de cero
/// (0.125 queda en 0.13, no en 0.12 como daría el redondeo bancario).
/// </summary>
public static class Money
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
