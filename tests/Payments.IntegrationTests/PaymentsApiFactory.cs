using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.UnitTests.Fakes;
using Payments.UnitTests.Infrastructure.Providers;

namespace Payments.IntegrationTests;

/// <summary>
/// Levanta la API completa en memoria con proveedores fake. Cada test crea su propia factory,
/// así cada uno arranca con el almacenamiento vacío.
/// </summary>
public sealed class PaymentsApiFactory(bool onlyPagaFacil = false, string? apiKey = "test-key", bool realAdapters = false)
    : WebApplicationFactory<Program>
{
    public FakePaymentProvider PagaFacil { get; } = new(PagaFacilFeePolicy.Name);
    public FakePaymentProvider CazaPagos { get; } = new(CazaPagosFeePolicy.Name);

    // Con realAdapters: el HTTP falso que reemplaza a cada proveedor debajo del adapter y del pipeline reales.
    public StubHttpHandler PagaFacilHttp { get; } = new();
    public StubHttpHandler CazaPagosHttp { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Pisa también una PROVIDER_API_KEY real del entorno: estos tests nunca tocan a los proveedores.
        builder.UseSetting("PROVIDER_API_KEY", apiKey ?? string.Empty);

        if (realAdapters)
        {
            // Tiempos cortos para que los timeouts y reintentos no hagan lentos los tests.
            builder.UseSetting("Providers:Resilience:AttemptTimeout", "00:00:00.200");
            builder.UseSetting("Providers:Resilience:RetryBaseDelay", "00:00:00.001");
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient(PagaFacilFeePolicy.Name).ConfigurePrimaryHttpMessageHandler(() => PagaFacilHttp);
                services.AddHttpClient(CazaPagosFeePolicy.Name).ConfigurePrimaryHttpMessageHandler(() => CazaPagosHttp);
            });
            return;
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPaymentProvider>();
            services.AddSingleton<IPaymentProvider>(PagaFacil);

            if (onlyPagaFacil)
            {
                // Sin CazaPagos nadie soporta Transfer: sirve para probar el 422.
                services.RemoveAll<IFeePolicy>();
                services.AddSingleton<IFeePolicy, PagaFacilFeePolicy>();
            }
            else
            {
                services.AddSingleton<IPaymentProvider>(CazaPagos);
            }
        });
    }
}
