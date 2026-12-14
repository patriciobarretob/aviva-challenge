using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.Application.Orders;

public enum MatchKind
{
    None,
    One,
    Many,
}

public sealed record ReconciliationMatch(MatchKind Kind, ProviderOrder? Match);

/// <summary>
/// Busca, entre las órdenes del proveedor, la que corresponde a una orden local cuyo create
/// no tuvo respuesta clara. Es una heurística: los proveedores no aceptan una referencia externa
/// y su listado no trae fecha, así que se compara método y productos (nombre y precio, sin
/// importar el orden), saltando los ids ya vinculados a otra orden local.
/// Solo se acepta un match único; con varios no se adivina.
/// </summary>
public static class ReconciliationMatcher
{
    public static ReconciliationMatch Match(Order order, IEnumerable<ProviderOrder> candidates, IReadOnlySet<string> linkedIds)
    {
        var matches = candidates
            .Where(c => !linkedIds.Contains(c.Id))
            .Where(c => c.Method == order.Method)
            .Where(c => SameProducts(order.Products, c.Products))
            .Take(2)
            .ToList();

        return matches.Count switch
        {
            0 => new ReconciliationMatch(MatchKind.None, null),
            1 => new ReconciliationMatch(MatchKind.One, matches[0]),
            _ => new ReconciliationMatch(MatchKind.Many, null),
        };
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
