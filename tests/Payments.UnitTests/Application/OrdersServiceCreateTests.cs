using Payments.Application.Idempotency;
using Payments.Domain;
using Payments.Domain.Orders;
using Payments.UnitTests.Fakes;

namespace Payments.UnitTests.Application;

public class OrdersServiceCreateTests
{
    private readonly OrdersServiceFixture _f = new();

    [Fact]
    public async Task Create_goes_to_the_cheapest_provider_and_stores_its_id_fees_and_taxes()
    {
        _f.CazaPagos.Fees = [new("Card Fee", 30.00m)];
        _f.CazaPagos.Taxes = [new("IVA", 4.80m)];

        // Card 6000: PagaFacil 60.00 contra CazaPagos 30.00.
        var order = await _f.CreateAsync(PaymentMethod.Card, 6000m);

        Assert.Equal(OrderStatus.Created, order.Status);
        Assert.Equal("CazaPagos", order.ProviderName);
        Assert.Equal("CazaPagos-1", order.ProviderOrderId);
        Assert.Equal([new OrderFee("Card Fee", 30.00m)], order.Fees);
        Assert.Equal([new OrderTax("IVA", 4.80m)], order.Taxes);
        Assert.Equal(1, _f.CazaPagos.CreateCalls);
        Assert.Equal(0, _f.PagaFacil.CreateCalls);
        Assert.Same(order, _f.Repository.Get(order.Id));
    }

    [Fact]
    public async Task Provider_rejection_leaves_the_order_Failed()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Rejected("PagaFacil");

        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Equal(OrderStatus.Failed, order.Status);
        Assert.Equal(OrderFailureReason.ProviderRejected, order.FailureReason);
        Assert.Null(order.ProviderOrderId);
    }

    [Fact]
    public async Task Provider_unavailable_leaves_the_order_Unknown()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");

        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Equal(OrderStatus.Unknown, order.Status);
    }

    [Fact]
    public async Task Unexpected_provider_error_leaves_the_order_Unknown()
    {
        // Por ejemplo, el proveedor respondió 200 pero no pudimos leer el body: pudo haberla creado.
        _f.PagaFacil.CreateError = new InvalidOperationException("bad json");

        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Equal(OrderStatus.Unknown, order.Status);
    }

    [Fact]
    public async Task Logs_a_warning_when_provider_fees_differ_from_the_local_quote()
    {
        _f.PagaFacil.Fees = [new("Cash Fee", 20.00m)];

        await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Single(_f.FeeWarnings());
    }

    [Fact]
    public async Task No_warning_when_provider_fees_match_the_local_quote()
    {
        _f.PagaFacil.Fees = [new("Cash Fee", 15.00m)];

        await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Empty(_f.FeeWarnings());
    }

    // ---- Fallback: solo si la request nunca llegó al proveedor más barato

    [Fact]
    public async Task Falls_back_to_the_next_cheapest_provider_when_the_request_never_reached_the_cheapest()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.NotReached("PagaFacil");
        _f.CazaPagos.Fees = [new("Card Fee", 20.00m)];

        // Card 1000: PagaFacil 10.00 (más barato, no alcanzable) y luego CazaPagos 20.00.
        var order = await _f.CreateAsync(PaymentMethod.Card, 1000m);

        Assert.Equal(OrderStatus.Created, order.Status);
        Assert.Equal("CazaPagos", order.ProviderName);
        Assert.Equal("CazaPagos-1", order.ProviderOrderId);
        Assert.Equal(0, _f.PagaFacil.OrderCount);
        Assert.Equal(1, _f.CazaPagos.CreateCalls);
        Assert.Empty(_f.FeeWarnings()); // se compara contra la cotización de CazaPagos
    }

    [Fact]
    public async Task No_fallback_after_a_timeout_because_the_first_provider_may_have_created_it()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");

        var order = await _f.CreateAsync(PaymentMethod.Card, 1000m);

        Assert.Equal(OrderStatus.Unknown, order.Status);
        Assert.Equal("PagaFacil", order.ProviderName);
        Assert.Equal(0, _f.CazaPagos.CreateCalls);
    }

    [Fact]
    public async Task No_fallback_after_a_rejection()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Rejected("PagaFacil");

        var order = await _f.CreateAsync(PaymentMethod.Card, 1000m);

        Assert.Equal(OrderStatus.Failed, order.Status);
        Assert.Equal(0, _f.CazaPagos.CreateCalls);
    }

    [Fact]
    public async Task Failed_when_no_provider_received_the_request()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.NotReached("PagaFacil");
        _f.CazaPagos.CreateError = FakePaymentProvider.NotReached("CazaPagos");

        var order = await _f.CreateAsync(PaymentMethod.Card, 1000m);

        Assert.Equal(OrderStatus.Failed, order.Status);
        Assert.Equal(OrderFailureReason.NoProviderReached, order.FailureReason);
        Assert.Equal(1, _f.PagaFacil.CreateCalls);
        Assert.Equal(1, _f.CazaPagos.CreateCalls);
    }

    [Fact]
    public async Task Failed_when_the_only_provider_for_the_method_was_not_reached()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.NotReached("PagaFacil");

        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        Assert.Equal(OrderStatus.Failed, order.Status);
        Assert.Equal(OrderFailureReason.NoProviderReached, order.FailureReason);
        Assert.Equal(0, _f.CazaPagos.CreateCalls);
    }

    [Fact]
    public async Task Invalid_order_is_not_stored_and_no_provider_is_called()
    {
        await Assert.ThrowsAsync<InvalidOrderException>(() => _f.CreateAsync(PaymentMethod.Cash));

        Assert.Empty(_f.Repository.List());
        Assert.Equal(0, _f.PagaFacil.CreateCalls);
    }

    [Fact]
    public async Task Same_key_and_payload_returns_the_same_order_and_calls_the_provider_once()
    {
        var command = OrdersServiceFixture.Command(PaymentMethod.Cash, 2221m, 1200m);

        var first = await _f.Service.CreateAsync("key-1", command, CancellationToken.None);
        var second = await _f.Service.CreateAsync("key-1", command, CancellationToken.None);

        Assert.Same(first, second);
        Assert.Equal(1, _f.PagaFacil.CreateCalls);
        Assert.Single(_f.Repository.List());
    }

    [Fact]
    public async Task Same_key_with_a_different_payload_is_a_conflict()
    {
        await _f.Service.CreateAsync("key-1", OrdersServiceFixture.Command(PaymentMethod.Cash, 100m), CancellationToken.None);

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            _f.Service.CreateAsync("key-1", OrdersServiceFixture.Command(PaymentMethod.Cash, 200m), CancellationToken.None));
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_create_one_order()
    {
        _f.PagaFacil.CreateDelay = TimeSpan.FromMilliseconds(50);
        var command = OrdersServiceFixture.Command(PaymentMethod.Cash, 100m);

        var orders = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => _f.Service.CreateAsync("key-1", command, CancellationToken.None))));

        Assert.Single(orders.Select(o => o.Id).Distinct());
        Assert.Equal(1, _f.PagaFacil.CreateCalls);
    }
}
