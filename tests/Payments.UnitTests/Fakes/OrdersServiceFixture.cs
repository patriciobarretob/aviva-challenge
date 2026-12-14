using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Payments.Application.Concurrency;
using Payments.Application.Orders;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Infrastructure;

namespace Payments.UnitTests.Fakes;

/// <summary>
/// Arma un OrdersService real con las dos políticas de comisión reales, repositorio e
/// idempotencia en memoria reales, y proveedores fake.
/// </summary>
public sealed class OrdersServiceFixture
{
    public FakePaymentProvider PagaFacil { get; } = new(PagaFacilFeePolicy.Name);
    public FakePaymentProvider CazaPagos { get; } = new(CazaPagosFeePolicy.Name);
    public InMemoryOrderRepository Repository { get; } = new();
    public FakeLogger<OrdersService> Logger { get; } = new();
    public OrdersService Service { get; }

    public OrdersServiceFixture()
    {
        IFeePolicy[] policies = [new PagaFacilFeePolicy(), new CazaPagosFeePolicy()];
        Service = new OrdersService(
            Repository,
            new InMemoryIdempotencyStore(),
            new ProviderSelector(policies),
            new ProviderRegistry(policies, [PagaFacil, CazaPagos]),
            new KeyedLock(),
            TimeProvider.System,
            Logger);
    }

    public static CreateOrderCommand Command(PaymentMethod method, params decimal[] prices) =>
        new(method, prices.Select((p, i) => new Product($"Item {i + 1}", p)).ToArray());

    public Task<Payments.Domain.Orders.Order> CreateAsync(PaymentMethod method, params decimal[] prices) =>
        Service.CreateAsync(Guid.NewGuid().ToString(), Command(method, prices), CancellationToken.None);

    public IReadOnlyList<FakeLogRecord> Warnings() =>
        Logger.Collector.GetSnapshot().Where(r => r.Level == LogLevel.Warning).ToList();

    /// <summary>Solo los warnings de comisiones distintas a la cotización local.</summary>
    public IReadOnlyList<FakeLogRecord> FeeWarnings() =>
        Warnings().Where(w => w.Message.Contains("charged", StringComparison.Ordinal)).ToList();
}
