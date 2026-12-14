using Microsoft.AspNetCore.Mvc;
using Payments.Application.Products;

namespace Payments.Api.Controllers;

[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductCatalog catalog) : ControllerBase
{
    [HttpGet]
    public IReadOnlyList<CatalogProduct> GetAll() => catalog.GetAll();
}
