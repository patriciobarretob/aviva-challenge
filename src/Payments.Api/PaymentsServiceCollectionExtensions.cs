using Payments.Application.Concurrency;
using Payments.Application.Idempotency;
using Payments.Application.Orders;
using Payments.Application.Products;
using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.Infrastructure;
using Payments.Infrastructure.Providers;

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

    /// <summary>
    /// Registra los adapters reales. La key sale de PROVIDER_API_KEY (variable de entorno o .env vía
    /// docker compose); sin ella la API no arranca, porque cada llamada terminaría en un 401.
    /// Los adapters son singleton y piden un HttpClient por llamada a IHttpClientFactory, que maneja
    /// el pool de conexiones.
    /// </summary>
    public static IServiceCollection AddPaymentProviders(this IServiceCollection services, IConfiguration configuration)
    {
        var apiKey = configuration["PROVIDER_API_KEY"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("PROVIDER_API_KEY is not set. Copy .env.example to .env and fill in the key.");
        }

        var resilience = configuration.GetSection("Providers:Resilience").Get<ProviderResilienceOptions>() ?? new ProviderResilienceOptions();

        AddClient(PagaFacilFeePolicy.Name);
        AddClient(CazaPagosFeePolicy.Name);
        services.AddSingleton<IPaymentProvider, PagaFacilProvider>();
        services.AddSingleton<IPaymentProvider, CazaPagosProvider>();

        return services;

        void AddClient(string providerName)
        {
            var baseUrl = configuration[$"Providers:{providerName}:BaseUrl"]
                ?? throw new InvalidOperationException($"Providers:{providerName}:BaseUrl is not set.");
            services.AddProviderHttpClient(providerName, new Uri(baseUrl), apiKey, resilience);
        }
    }
}
