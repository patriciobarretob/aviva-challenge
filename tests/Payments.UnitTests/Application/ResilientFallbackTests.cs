using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Payments.Application.Concurrency;
using Payments.Application.Orders;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;
using Payments.Infrastructure;
using Payments.Infrastructure.Providers;
using Payments.UnitTests.Fakes;
using Payments.UnitTests.Infrastructure.Providers;

namespace Payments.UnitTests.Application;

/// <summary>
/// Fallback de punta a punta: OrdersService, adapters reales y pipeline real sobre HTTP falso.
/// Con el circuito de PagaFacil abierto, un create de Card va a CazaPagos sin tocar a PagaFacil.
/// </summary>
public sealed class ResilientFallbackTests : IDisposable
{
    private readonly StubHttpHandler _pagaFacilHttp = new();
    private readonly StubHttpHandler _cazaPagosHttp = new();
    private readonly ServiceProvider _services;
    private readonly PagaFacilProvider _pagaFacil;
    private readonly OrdersService _orders;

    public ResilientFallbackTests()
    {
        var services = new ServiceCollection();
        var url = new Uri("https://provider.test/");
        services.AddProviderHttpClient(PagaFacilFeePolicy.Name, url, "test-key", ProviderResilienceTests.EagerCircuit).ConfigurePrimaryHttpMessageHandler(() => _pagaFacilHttp);
        services.AddProviderHttpClient(CazaPagosFeePolicy.Name, url, "test-key", ProviderResilienceTests.EagerCircuit).ConfigurePrimaryHttpMessageHandler(() => _cazaPagosHttp);
        _services = services.BuildServiceProvider();
        var factory = _services.GetRequiredService<IHttpClientFactory>();
        _pagaFacil = new PagaFacilProvider(factory);

        IFeePolicy[] policies = [new PagaFacilFeePolicy(), new CazaPagosFeePolicy()];
        _orders = new OrdersService(
            new InMemoryOrderRepository(),
            new InMemoryIdempotencyStore(),
            new ProviderSelector(policies),
            new ProviderRegistry(policies, [_pagaFacil, new CazaPagosProvider(factory)]),
            new KeyedLock(),
            TimeProvider.System,
            NullLogger<OrdersService>.Instance);
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Card_order_goes_to_CazaPagos_while_the_PagaFacil_circuit_is_open()
    {
        // Dos fallas abren el circuito de PagaFacil (MinimumThroughput = 2 en las opciones de test).
        _pagaFacilHttp.RespondJson("{}", HttpStatusCode.InternalServerError);
        for (var i = 0; i < 2; i++)
        {
            await Assert.ThrowsAsync<ProviderUnavailableException>(() =>
                _pagaFacil.CreateAsync(PaymentMethod.Card, [new Product("A", 1000m)], Ct));
        }

        _cazaPagosHttp.RespondJson("""
            { "orderId": "c-1", "status": "Pending", "method": "CreditCard",
              "fees": [ { "title": "Sales Commision", "amount": 20 } ],
              "taxes": [ { "tax": "IVA", "amount": 153 } ],
              "products": [ { "name": "Item 1", "unitPrice": 1000 } ] }
            """);

        // A 1000, Card cuesta 10 en PagaFacil y 20 en CazaPagos: PagaFacil sería la elegida.
        var order = await _orders.CreateAsync("key-1", OrdersServiceFixture.Command(PaymentMethod.Card, 1000m), Ct);

        Assert.Equal(OrderStatus.Created, order.Status);
        Assert.Equal(CazaPagosFeePolicy.Name, order.ProviderName);
        Assert.Equal("c-1", order.ProviderOrderId);
        Assert.Equal(2, _pagaFacilHttp.Requests.Count);
    }
}
