using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;
using Payments.UnitTests.Fakes;

namespace Payments.UnitTests.Application;

public class OrdersServiceTransitionTests
{
    private readonly OrdersServiceFixture _f = new();

    [Fact]
    public async Task Pay_calls_the_provider_then_marks_the_order_Paid()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        var paid = await _f.Service.PayAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Paid, paid!.Status);
        Assert.Equal(1, _f.PagaFacil.PayCalls);
        Assert.Equal(ProviderOrderStatus.Paid, _f.PagaFacil.StatusOf(order.ProviderOrderId!));
    }

    [Fact]
    public async Task Paying_twice_does_not_call_the_provider_again()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);

        await _f.Service.PayAsync(order.Id, CancellationToken.None);
        var again = await _f.Service.PayAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Paid, again!.Status);
        Assert.Equal(1, _f.PagaFacil.PayCalls);
    }

    [Fact]
    public async Task Paying_a_cancelled_order_is_rejected_without_calling_the_provider()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        await _f.Service.CancelAsync(order.Id, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidTransitionException>(() => _f.Service.PayAsync(order.Id, CancellationToken.None));

        Assert.Equal(0, _f.PagaFacil.PayCalls);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public async Task Pay_with_the_provider_down_keeps_the_order_as_it_was()
    {
        var order = await _f.CreateAsync(PaymentMethod.Cash, 100m);
        _f.PagaFacil.Error = FakePaymentProvider.Unavailable("PagaFacil");

        await Assert.ThrowsAsync<ProviderUnavailableException>(() => _f.Service.PayAsync(order.Id, CancellationToken.None));

        Assert.Equal(OrderStatus.Created, order.Status);
    }

    [Fact]
    public async Task Cancel_calls_the_provider_then_marks_the_order_Cancelled()
    {
        var order = await _f.CreateAsync(PaymentMethod.Transfer, 100m);

        var cancelled = await _f.Service.CancelAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Cancelled, cancelled!.Status);
        Assert.Equal(1, _f.CazaPagos.CancelCalls);
    }

    [Fact]
    public async Task Cancelling_twice_does_not_call_the_provider_again()
    {
        var order = await _f.CreateAsync(PaymentMethod.Transfer, 100m);

        await _f.Service.CancelAsync(order.Id, CancellationToken.None);
        await _f.Service.CancelAsync(order.Id, CancellationToken.None);

        Assert.Equal(1, _f.CazaPagos.CancelCalls);
    }

    [Fact]
    public async Task Cancelling_a_paid_order_is_rejected_without_calling_the_provider()
    {
        var order = await _f.CreateAsync(PaymentMethod.Transfer, 100m);
        await _f.Service.PayAsync(order.Id, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidTransitionException>(() => _f.Service.CancelAsync(order.Id, CancellationToken.None));

        Assert.Equal(0, _f.CazaPagos.CancelCalls);
    }

    [Fact]
    public async Task Cancel_with_the_provider_down_keeps_the_order_as_it_was_and_a_retry_works()
    {
        var order = await _f.CreateAsync(PaymentMethod.Transfer, 100m);
        _f.CazaPagos.Error = FakePaymentProvider.Unavailable("CazaPagos");

        await Assert.ThrowsAsync<ProviderUnavailableException>(() => _f.Service.CancelAsync(order.Id, CancellationToken.None));
        Assert.Equal(OrderStatus.Created, order.Status);

        _f.CazaPagos.Error = null;
        var retried = await _f.Service.CancelAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderStatus.Cancelled, retried!.Status);
    }

    [Fact]
    public async Task Pay_or_cancel_on_an_unknown_id_returns_null()
    {
        Assert.Null(await _f.Service.PayAsync(999, CancellationToken.None));
        Assert.Null(await _f.Service.CancelAsync(999, CancellationToken.None));
    }
}
