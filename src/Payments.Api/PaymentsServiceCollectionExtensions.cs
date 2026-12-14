using Payments.Application.Concurrency;
using Payments.Application.Idempotency;
using Payments.Application.Orders;
using Payments.Application.Products;
using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.Infrastructure;

namespace Payments.Api;

public static class PaymentsServiceCollectionExtensions
{
    /// <summary>
    /// Registra el núcleo. Todo es singleton porque el estado vive en memoria y los locks deben
    /// ser compartidos. El orden de las políticas de comisión importa: define el desempate.
    /// Los IPaymentProvider reales se registran aparte (fase 4); ProviderRegistry falla al
    /// resolverse si una política no tiene su proveedor.
    /// </summary>
    public static IServiceCollection AddPaymentsCore(this IServiceCollection services)
    {
        services.AddSingleton<IFeePolicy, PagaFacilFeePolicy>();
        services.AddSingleton<IFeePolicy, CazaPagosFeePolicy>();
        services.AddSingleton<ProviderSelector>();
        services.AddSingleton<ProviderRegistry>();

        services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();
        services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        services.AddSingleton<IProductCatalog, InMemoryProductCatalog>();
        services.AddSingleton<KeyedLock>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<OrdersService>();

        return services;
    }
}
