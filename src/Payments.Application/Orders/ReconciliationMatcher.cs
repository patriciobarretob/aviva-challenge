using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.Application.Orders;

public enum MatchKind
{
    None,
    One,
    Many,
    Deferred,
}

public sealed record ReconciliationMatch(MatchKind Kind, ProviderOrder? Match);

/// <summary>
/// Busca, entre las órdenes del proveedor, la que corresponde a una orden local cuyo create
/// no tuvo respuesta clara. Es una heurística: los proveedores no aceptan una referencia externa
/// y su listado no trae fecha, así que se compara método y productos (nombre y precio, sin
/// importar el orden), saltando los ids ya vinculados a otra orden local.
/// Solo se acepta un match único; con varios no se adivina.
/// Si hay un match pero otra orden local con el mismo payload sigue con su create en vuelo,
/// el resultado es Deferred: esa orden del proveedor puede ser la de ese create, que todavía no
/// tiene su ProviderOrderId. Se vuelve a intentar en la próxima lectura.
/// </summary>
public static class ReconciliationMatcher
{
    public static ReconciliationMatch Match(Order order, IEnumerable<ProviderOrder> candidates, IReadOnlySet<string> linkedIds,
        IEnumerable<Order> inFlight)
    {
        var matches = candidates
            .Where(c => !linkedIds.Contains(c.Id))
            .Where(c => c.Method == order.Method)
            .Where(c => SameProducts(order.Products, c.Products))
            .Take(2)
            .ToList();

        if (matches.Count == 0)
        {
            return new ReconciliationMatch(MatchKind.None, null);
        }

        if (inFlight.Any(o => o.Method == order.Method && SameProducts(order.Products, o.Products)))
        {
            return new ReconciliationMatch(MatchKind.Deferred, null);
        }

        return matches.Count == 1
            ? new ReconciliationMatch(MatchKind.One, matches[0])
            : new ReconciliationMatch(MatchKind.Many, null);
    }

    private static bool SameProducts(IReadOnlyList<Product> local, IReadOnlyList<Product> remote) =>
        local.Count == remote.Count && Normalize(local).SequenceEqual(Normalize(remote));

    // Se ordena para que el orden de los productos no importe, y se redondea el precio porque
    // el proveedor lo devuelve como double ya convertido a decimal.
    private static IEnumerable<(string Name, decimal Price)> Normalize(IEnumerable<Product> products) =>
        products
            .Select(p => (p.Name, Price: Money.Round(p.UnitPrice)))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ThenBy(p => p.Price);
}
