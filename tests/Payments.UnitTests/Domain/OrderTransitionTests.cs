using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.UnitTests.Domain;

public class OrderTransitionTests
{
    public enum OrderAction { Pay, Cancel, MarkCreated, MarkUnknown, MarkFailed }

    // Estado esperado después de la acción, o null cuando la acción debe rechazarse.
    // Se listan todos los pares (estado, acción) para ver la máquina de estados completa en un solo lugar.
    public static TheoryData<OrderStatus, OrderAction, OrderStatus?> Transitions => new()
    {
        // Pay: solo desde Created. Pagar una orden Paid no hace nada.
        { OrderStatus.Creating, OrderAction.Pay, null },
        { OrderStatus.Created, OrderAction.Pay, OrderStatus.Paid },
        { OrderStatus.Paid, OrderAction.Pay, OrderStatus.Paid },
        { OrderStatus.Cancelled, OrderAction.Pay, null },
        { OrderStatus.Failed, OrderAction.Pay, null },
        { OrderStatus.Unknown, OrderAction.Pay, null },

        // Cancel: solo desde Created. Cancelar una orden Cancelled no hace nada.
        { OrderStatus.Creating, OrderAction.Cancel, null },
        { OrderStatus.Created, OrderAction.Cancel, OrderStatus.Cancelled },
        { OrderStatus.Paid, OrderAction.Cancel, null },
        { OrderStatus.Cancelled, OrderAction.Cancel, OrderStatus.Cancelled },
        { OrderStatus.Failed, OrderAction.Cancel, null },
        { OrderStatus.Unknown, OrderAction.Cancel, null },

        // MarkCreated: el proveedor confirmó la orden (directo o por reconciliación).
        { OrderStatus.Creating, OrderAction.MarkCreated, OrderStatus.Created },
        { OrderStatus.Created, OrderAction.MarkCreated, null },
        { OrderStatus.Paid, OrderAction.MarkCreated, null },
        { OrderStatus.Cancelled, OrderAction.MarkCreated, null },
        { OrderStatus.Failed, OrderAction.MarkCreated, null },
        { OrderStatus.Unknown, OrderAction.MarkCreated, OrderStatus.Created },

        // MarkUnknown: la llamada de creación terminó sin respuesta clara. Solo desde Creating.
        { OrderStatus.Creating, OrderAction.MarkUnknown, OrderStatus.Unknown },
        { OrderStatus.Created, OrderAction.MarkUnknown, null },
        { OrderStatus.Paid, OrderAction.MarkUnknown, null },
        { OrderStatus.Cancelled, OrderAction.MarkUnknown, null },
        { OrderStatus.Failed, OrderAction.MarkUnknown, null },
        { OrderStatus.Unknown, OrderAction.MarkUnknown, null },

        // MarkFailed: el proveedor rechazó la orden, o la reconciliación no encontró nada.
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

    // La aplicación llama EnsureCanPay / EnsureCanCancel antes de llamar al proveedor,
    // así que deben coincidir con Pay / Cancel y no deben cambiar el estado.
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

    [Fact]
    public void Fees_and_taxes_cannot_be_modified_through_a_cast()
    {
        var order = OrderIn(OrderStatus.Creating);
        order.MarkCreated("prov-1", [new("Cash Fee", 15.00m)], [new("IVA", 2.40m)]);

        Assert.Throws<NotSupportedException>(() => ((IList<OrderFee>)order.Fees)[0] = new("Cash Fee", 0m));
        Assert.Throws<NotSupportedException>(() => ((IList<OrderTax>)order.Taxes)[0] = new("IVA", 0m));
    }

    [Fact]
    public void Changing_the_input_arrays_after_MarkCreated_does_not_change_the_order()
    {
        var order = OrderIn(OrderStatus.Creating);
        OrderFee[] fees = [new("Cash Fee", 15.00m)];
        OrderTax[] taxes = [new("IVA", 2.40m)];
        order.MarkCreated("prov-1", fees, taxes);

        fees[0] = new("Cash Fee", 0m);
        taxes[0] = new("IVA", 0m);

        Assert.Equal(15.00m, order.Fees[0].Amount);
        Assert.Equal(2.40m, order.Taxes[0].Amount);
    }

    // Comisiones e impuestos vienen de nuestros adapters, así que un null es un bug nuestro.
    [Fact]
    public void MarkCreated_rejects_null_fees_or_taxes()
    {
        var order = OrderIn(OrderStatus.Creating);

        Assert.Throws<ArgumentNullException>(() => order.MarkCreated("prov-1", null!, []));
        Assert.Throws<ArgumentNullException>(() => order.MarkCreated("prov-1", [], null!));
        Assert.Equal(OrderStatus.Creating, order.Status);
    }

    [Theory]
    [InlineData(OrderFailureReason.ProviderRejected)]
    [InlineData(OrderFailureReason.NoProviderReached)]
    [InlineData(OrderFailureReason.NotFoundAtProvider)]
    public void MarkFailed_stores_the_reason(OrderFailureReason reason)
    {
        var order = OrderIn(OrderStatus.Creating);

        order.MarkFailed(reason);

        Assert.Equal(reason, order.FailureReason);
    }

    [Theory]
    [InlineData(OrderStatus.Creating)]
    [InlineData(OrderStatus.Created)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Unknown)]
    public void Orders_that_did_not_fail_have_no_failure_reason(OrderStatus status)
    {
        Assert.Null(OrderIn(status).FailureReason);
    }

    // El fallback cambia de proveedor solo mientras el create no llegó a ningún proveedor.
    [Fact]
    public void ReassignProvider_changes_the_provider_while_Creating()
    {
        var order = OrderIn(OrderStatus.Creating);

        order.ReassignProvider("CazaPagos");

        Assert.Equal("CazaPagos", order.ProviderName);
        Assert.Equal(OrderStatus.Creating, order.Status);
    }

    [Theory]
    [InlineData(OrderStatus.Created)]
    [InlineData(OrderStatus.Paid)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Failed)]
    [InlineData(OrderStatus.Unknown)]
    public void ReassignProvider_is_rejected_after_Creating(OrderStatus status)
    {
        var order = OrderIn(status);

        Assert.Throws<InvalidTransitionException>(() => order.ReassignProvider("CazaPagos"));
        Assert.Equal("PagaFacil", order.ProviderName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ReassignProvider_requires_a_name(string name)
    {
        Assert.Throws<ArgumentException>(() => OrderIn(OrderStatus.Creating).ReassignProvider(name));
    }

    private static void Apply(Order order, OrderAction action)
    {
        switch (action)
        {
            case OrderAction.Pay: order.Pay(); break;
            case OrderAction.Cancel: order.Cancel(); break;
            case OrderAction.MarkCreated: order.MarkCreated("prov-1", [], []); break;
            case OrderAction.MarkUnknown: order.MarkUnknown(); break;
            case OrderAction.MarkFailed: order.MarkFailed(OrderFailureReason.ProviderRejected); break;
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
            case OrderStatus.Failed: order.MarkFailed(OrderFailureReason.ProviderRejected); break;
            case OrderStatus.Unknown: order.MarkUnknown(); break;
            default: throw new ArgumentOutOfRangeException(nameof(status));
        }

        Assert.Equal(status, order.Status);
        return order;
    }
}
