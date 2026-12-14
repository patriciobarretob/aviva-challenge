using Payments.Domain;

namespace Payments.Infrastructure.Providers;

/// <summary>Conversión de los montos de los proveedores (double, su contrato) a decimal. Solo en el borde.</summary>
internal static class ProviderMoney
{
    public static decimal ToDecimal(double value) => Money.Round((decimal)value);

    public static double ToDouble(decimal value) => (double)value;
}
