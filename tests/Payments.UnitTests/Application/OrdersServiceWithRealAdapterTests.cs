using System.Net;
using System.Text;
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
/// OrdersService con el adapter real de PagaFacil sobre un HTTP falso. Cubre lo que pasa en el
/// servicio cuando el proveedor responde 200 pero sin un status que podamos confiar.
/// </summary>
public class OrdersServiceWithRealAdapterTests
{
    private const string WithoutStatus = """
        { "orderId": "p-1", "method": "Cash",
          "fees": [ { "name": "Sales Commision", "amount": 15 } ],
          "products": [ { "name": "Item 1", "unitPrice": 100 } ] }
        """;

    private const string Pending = """
        { "orderId": "p-1", "status": "Pending", "method": "Cash",
          "fees": [ { "name": "Sales Commision", "amount": 15 } ],
          "products": [ { "name": "Item 1", "unitPrice": 100 } ] }
        """;

    private readonly StubHttpHandler _http = new();
    private readonly OrdersService _service;

    // Lo que responde GET /Order en cada momento del test.
    private string _list = "[]";

    public OrdersServiceWithRealAdapterTests()
    {
        _http.Respond = (request, _) =>
        {
            var json = request.Method == HttpMethod.Post ? WithoutStatus : _list;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        };

        IFeePolicy[] policies = [new PagaFacilFeePolicy(), new CazaPagosFeePolicy()];
        _service = new OrdersService(
            new InMemoryOrderRepository(),
            new InMemoryIdempotencyStore(),
            new ProviderSelector(policies),
            new ProviderRegistry(policies, [new PagaFacilProvider(new StubHttpClientFactory(_http)), new FakePaymentProvider(CazaPagosFeePolicy.Name)]),
            new KeyedLock(),
            TimeProvider.System,
            NullLogger<OrdersService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_answered_without_status_stays_Unknown_until_the_provider_answers_with_one()
    {
        var order = await _service.CreateAsync("key-1", OrdersServiceFixture.Command(PaymentMethod.Cash, 100m), Ct);
        Assert.Equal(OrderStatus.Unknown, order.Status);

        // La lista también llega sin status: no se puede reconciliar, sigue Unknown y el detalle sale stale.
        _list = $"[{WithoutStatus}]";
        var view = await _service.GetAsync(order.Id, Ct);
        Assert.Equal(OrderStatus.Unknown, view!.Order.Status);
        Assert.True(view.Stale);

        // Cuando el proveedor vuelve a mandar status, la reconciliación la encuentra.
        _list = $"[{Pending}]";
        view = await _service.GetAsync(order.Id, Ct);
        Assert.Equal(OrderStatus.Created, view!.Order.Status);
        Assert.Equal("p-1", view.Order.ProviderOrderId);
        Assert.False(view.Stale);
    }
}
