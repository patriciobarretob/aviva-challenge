using System.Globalization;
using System.Text.Json;
using Payments.Domain;

namespace Payments.Application.Orders;

public sealed record CreateOrderCommand(PaymentMethod Method, IReadOnlyList<Product> Products)
{
    /// <summary>
    /// Huella del payload para la idempotencia. Se serializa a JSON para que los nombres con
    /// separadores no choquen, y los precios se normalizan para que 2221 y 2221.00 sean iguales.
    /// Tolera nulls: la validación del payload ocurre después, dentro de la creación.
    /// </summary>
    public string Fingerprint()
    {
        var products = (Products ?? [])
            .Select(p => p is null
                ? null
                : new { p.Name, UnitPrice = p.UnitPrice.ToString("0.############################", CultureInfo.InvariantCulture) });

        return JsonSerializer.Serialize(new { Method = Method.ToString(), Products = products });
    }
}
