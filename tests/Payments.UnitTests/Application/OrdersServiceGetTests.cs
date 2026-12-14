using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;
using Payments.UnitTests.Fakes;

namespace Payments.UnitTests.Application;

public class OrdersServiceGetTests
{
    private readonly OrdersServiceFixture _f = new();

    [Fact]
    public async Task Unknown_id_returns_null()
    {
        Assert.Null(await _f.Service.GetAsync(999, CancellationToken.None));
    }

    [Fact]
    public async Task List_returns_local_orders_newest_first_without_calling_providers()
    {
        var first = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        var second = await _f.CreateAsync(PaymentMethod.Transfer, 100m);
        _f.PagaFacil.Error = FakePaymentProvider.Unavailable("PagaFacil");

        var list = _f.Service.List();

        Assert.Equal([second.Id, first.Id], list.Select(o => o.Id));
        Assert.Equal(0, _f.PagaFacil.ListCalls + _f.PagaFacil.GetCalls);
    }

    // ---- Refresco del estado desde el proveedor

    [Theory]
    [InlineData(ProviderOrderStatus.Paid, OrderStatus.Paid)]
    [InlineData(ProviderOrderStatus.Cancelled, OrderStatus.Cancelled)]
    [InlineData(ProviderOrderStatus.Pending, OrderStatus.Created)]
    public async Task Detail_applies_the_provider_status_to_a_Created_order(ProviderOrderStatus remote, OrderStatus expected)
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.SetStatus(order.ProviderOrderId!, remote);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(expected, view!.Order.Status);
        Assert.False(view.Stale);
    }

    [Fact]
    public async Task Detail_keeps_the_local_status_and_warns_when_the_provider_contradicts_it()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        await _f.Service.PayAsync(order.Id, CancellationToken.None);
        _f.PagaFacil.SetStatus(order.ProviderOrderId!, ProviderOrderStatus.Cancelled);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Paid, view!.Order.Status);
        Assert.Contains(_f.Warnings(), w => w.Message.Contains("conflict", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Detail_with_the_provider_down_returns_local_data_marked_stale()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.Error = FakePaymentProvider.Unavailable("PagaFacil");

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.True(view!.Stale);
        Assert.Equal(OrderStatus.Created, view.Order.Status);
    }

    [Fact]
    public async Task Detail_of_a_Failed_order_does_not_call_the_provider()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Rejected("PagaFacil");
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Failed, view!.Order.Status);
        Assert.Equal(0, _f.PagaFacil.GetCalls + _f.PagaFacil.ListCalls);
    }

    // ---- Reconciliación de un create con resultado desconocido

    [Fact]
    public async Task Unknown_order_with_one_match_at_the_provider_becomes_Created()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        _f.PagaFacil.CreateStoresBeforeError = true; // el proveedor sí la creó
        var order = await _f.CreateAsync(PaymentMethod.Cash, 2221m, 1200m);
        Assert.Equal(OrderStatus.Unknown, order.Status);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Created, view!.Order.Status);
        Assert.Equal("PagaFacil-1", view.Order.ProviderOrderId);
    }

    [Fact]
    public async Task Unknown_order_with_no_match_at_the_provider_becomes_Failed()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Failed, view!.Order.Status);
        Assert.Equal(OrderFailureReason.NotFoundAtProvider, view.Order.FailureReason);
    }

    [Fact]
    public async Task Unknown_order_with_several_matches_stays_Unknown_and_warns()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.Seed(PaymentMethod.Cash, order.Products);
        _f.PagaFacil.Seed(PaymentMethod.Cash, order.Products);

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Unknown, view!.Order.Status);
        Assert.Contains(_f.Warnings(), w => w.Message.Contains("several", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Reconciliation_skips_provider_orders_already_linked_to_another_local_order()
    {
        var linked = await _f.CreateAsync(PaymentMethod.Cash, 100m); // ya vinculada a PagaFacil-1
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        var unknown = await _f.CreateAsync(PaymentMethod.Cash, 100m); // mismo payload, nunca llegó

        var view = await _f.Service.GetAsync(unknown.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Failed, view!.Order.Status);
        Assert.Equal("PagaFacil-1", linked.ProviderOrderId);
    }

    [Fact]
    public async Task Reconciliation_does_not_take_the_provider_order_of_a_create_still_in_flight()
    {
        // A: su create hizo timeout y nunca llegó al proveedor.
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        var unknown = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.CreateError = null;

        // B: mismo payload. El proveedor ya guardó PagaFacil-1 pero su respuesta todavía no llega.
        var release = new TaskCompletionSource();
        _f.PagaFacil.HoldCreateResponse = release.Task;
        var inFlight = _f.CreateAsync(PaymentMethod.Cash, 100m);
        await _f.PagaFacil.CreateStored.Task;

        var during = await _f.Service.GetAsync(unknown.Id, TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Unknown, during!.Order.Status);
        Assert.Null(during.Order.ProviderOrderId);

        release.SetResult();
        var created = await inFlight;
        Assert.Equal("PagaFacil-1", created.ProviderOrderId);

        // Con B ya vinculada, A no tiene match: nunca se creó.
        var after = await _f.Service.GetAsync(unknown.Id, TestContext.Current.CancellationToken);
        Assert.Equal(OrderStatus.Failed, after!.Order.Status);
        Assert.Null(after.Order.ProviderOrderId);
    }

    [Fact]
    public async Task Unknown_order_with_the_provider_down_stays_Unknown_and_stale()
    {
        _f.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.Error = FakePaymentProvider.Unavailable("PagaFacil");

        var view = await _f.Service.GetAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Unknown, view!.Order.Status);
        Assert.True(view.Stale);
    }
}
