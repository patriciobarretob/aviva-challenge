using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.UnitTests.Fakes;

namespace Payments.IntegrationTests;

/// <summary>
/// Levanta la API completa en memoria con proveedores fake. Cada test crea su propia factory,
/// así cada uno arranca con el almacenamiento vacío.
/// </summary>
public sealed class PaymentsApiFactory(bool onlyPagaFacil = false) : WebApplicationFactory<Program>
{
    public FakePaymentProvider PagaFacil { get; } = new(PagaFacilFeePolicy.Name);
    public FakePaymentProvider CazaPagos { get; } = new(CazaPagosFeePolicy.Name);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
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
