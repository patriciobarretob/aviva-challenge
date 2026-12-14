using Payments.Application.Products;

namespace Payments.Infrastructure;

/// <summary>Catálogo fijo de productos de ejemplo. Los precios cubren distintos tramos de comisión.</summary>
public sealed class InMemoryProductCatalog : IProductCatalog
{
    private static readonly IReadOnlyList<CatalogProduct> Products =
    [
        new(1, "Laptop Lenovo", 2221m),
        new(2, "Laptop Dell", 1200m),
        new(3, "Monitor 27 pulgadas", 4300m),
        new(4, "Teclado mecánico", 850m),
        new(5, "Mouse inalámbrico", 350m),
        new(6, "Audífonos", 1450m),
        new(7, "Silla de oficina", 5200m),
        new(8, "Cable USB-C", 120m),
    ];

    public IReadOnlyList<CatalogProduct> GetAll() => Products;
}
