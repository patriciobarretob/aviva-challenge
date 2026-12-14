using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.UnitTests.Domain;

public class OrderTransitionTests
{
    public enum OrderAction { Pay, Cancel, MarkCreated, MarkUnknown, MarkFailed }

    // Expected status after the action, or null when the action must be rejected.
    // Every (status, action) pair is listed so the whole state machine is visible in one place.
    public static TheoryData<OrderStatus, OrderAction, OrderStatus?> Transitions => new()
    {
        // Pay: only from Created. Paying a Paid order is a no-op.
        { OrderStatus.Creating, OrderAction.Pay, null },
        { OrderStatus.Created, OrderAction.Pay, OrderStatus.Paid },
        { OrderStatus.Paid, OrderAction.Pay, OrderStatus.Paid },
        { OrderStatus.Cancelled, OrderAction.Pay, null },
        { OrderStatus.Failed, OrderAction.Pay, null },
        { OrderStatus.Unknown, OrderAction.Pay, null },

        // Cancel: only from Created. Cancelling a Cancelled order is a no-op.
        { OrderStatus.Creating, OrderAction.Cancel, null },
        { OrderStatus.Created, OrderAction.Cancel, OrderStatus.Cancelled },
        { OrderStatus.Paid, OrderAction.Cancel, null },
        { OrderStatus.Cancelled, OrderAction.Cancel, OrderStatus.Cancelled },
        { OrderStatus.Failed, OrderAction.Cancel, null },
        { OrderStatus.Unknown, OrderAction.Cancel, null },

        // MarkCreated: provider confirmed the order (directly or by reconciliation).
        { OrderStatus.Creating, OrderAction.MarkCreated, OrderStatus.Created },
        { OrderStatus.Created, OrderAction.MarkCreated, null },
        { OrderStatus.Paid, OrderAction.MarkCreated, null },
        { OrderStatus.Cancelled, OrderAction.MarkCreated, null },
        { OrderStatus.Failed, OrderAction.MarkCreated, null },
        { OrderStatus.Unknown, OrderAction.MarkCreated, OrderStatus.Created },

        // MarkUnknown: the create call ended without a clear answer. Only while Creating.
        { OrderStatus.Creating, OrderAction.MarkUnknown, OrderStatus.Unknown },
        { OrderStatus.Created, OrderAction.MarkUnknown, null },
        { OrderStatus.Paid, OrderAction.MarkUnknown, null },
        { OrderStatus.Cancelled, OrderAction.MarkUnknown, null },
        { OrderStatus.Failed, OrderAction.MarkUnknown, null },
        { OrderStatus.Unknown, OrderAction.MarkUnknown, null },

        // MarkFailed: the provider rejected the order, or reconciliation found nothing.
        { OrderStatus.Creating, OrderAction.MarkFailed, OrderStatus.Failed },
        { OrderStatus.Created, OrderAction.MarkFailed, null },
        { OrderStatus.Paid, OrderAction.MarkFailed, null },
        { OrderStatus.Cancelled, OrderAction.MarkFailed, null },
        { OrderStatus.Failed, OrderAction.MarkFailed, null },
        { OrderStatus.Unknown, OrderAction.MarkFailed, OrderStatus.Failed },
    };

    [Theory]
    [MemberData(nameof(Transitions))]
    public void State_machine(OrderStatus from, OrderAction action, OrderStatus? expected)
    {
        var order = OrderIn(from);

        if (expected is null)
        {
            var ex = Assert.Throws<InvalidTransitionException>(() => Apply(order, action));
            Assert.Equal(from, ex.From);
            Assert.Equal(from, order.Status);
        }
        else
        {
            Apply(order, action);
            Assert.Equal(expected, order.Status);
        }
    }

    // The application checks EnsureCanPay / EnsureCanCancel before calling the provider,
    // so they must agree with Pay / Cancel and must not change the state.
    [Theory]
    [MemberData(nameof(Transitions))]
    public void Ensure_checks_agree_with_pay_and_cancel(OrderStatus from, OrderAction action, OrderStatus? expected)
    {
        if (action is not (OrderAction.Pay or OrderAction.Cancel))
        {
            return;
        }

        var order = OrderIn(from);
        Action check = action == OrderAction.Pay ? order.EnsureCanPay : order.EnsureCanCancel;

        if (expected is null)
        {
            Assert.Throws<InvalidTransitionException>(check);
        }
        else
        {
            check();
        }

        Assert.Equal(from, order.Status);
    }

    [Fact]
    public void MarkCreated_stores_provider_id_fees_and_taxes()
    {
        var order = OrderIn(OrderStatus.Creating);
        OrderFee[] fees = [new("Cash Fee", 15.00m)];
        OrderTax[] taxes = [new("IVA", 2.40m)];

        order.MarkCreated("prov-123", fees, taxes);

        Assert.Equal("prov-123", order.ProviderOrderId);
        Assert.Equal(fees, order.Fees);
        Assert.Equal(taxes, order.Taxes);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void MarkCreated_requires_a_provider_order_id(string providerOrderId)
    {
        var order = OrderIn(OrderStatus.Creating);

        Assert.Throws<ArgumentException>(() => order.MarkCreated(providerOrderId, [], []));
        Assert.Equal(OrderStatus.Creating, order.Status);
    }

    private static void Apply(Order order, OrderAction action)
    {
        switch (action)
        {
            case OrderAction.Pay: order.Pay(); break;
            case OrderAction.Cancel: order.Cancel(); break;
            case OrderAction.MarkCreated: order.MarkCreated("prov-1", [], []); break;
            case OrderAction.MarkUnknown: order.MarkUnknown(); break;
            case OrderAction.MarkFailed: order.MarkFailed(); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    private static Order OrderIn(OrderStatus status)
    {
        var order = Order.Create(1, PaymentMethod.Card, [new("Item", 100m)], "PagaFacil", DateTimeOffset.UnixEpoch);

        switch (status)
        {
            case OrderStatus.Creating: break;
            case OrderStatus.Created: order.MarkCreated("prov-1", [], []); break;
            case OrderStatus.Paid: order.MarkCreated("prov-1", [], []); order.Pay(); break;
            case OrderStatus.Cancelled: order.MarkCreated("prov-1", [], []); order.Cancel(); break;
            case OrderStatus.Failed: order.MarkFailed(); break;
            case OrderStatus.Unknown: order.MarkUnknown(); break;
            default: throw new ArgumentOutOfRangeException(nameof(status));
        }

        Assert.Equal(status, order.Status);
        return order;
    }
}
