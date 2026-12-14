namespace Payments.Application.Products;

public sealed record CatalogProduct(int Id, string Name, decimal UnitPrice);

public interface IProductCatalog
{
    IReadOnlyList<CatalogProduct> GetAll();
}
