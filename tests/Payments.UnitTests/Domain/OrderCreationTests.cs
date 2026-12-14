using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.UnitTests.Domain;

public class OrderCreationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_order_sums_products_and_starts_in_Creating()
    {
        Product[] products = [new("Laptop Lenovo", 2221m), new("Laptop Dell", 1200m)];

        var order = Order.Create(1, PaymentMethod.Cash, products, "PagaFacil", Now);

        Assert.Equal(1, order.Id);
        Assert.Equal(3421m, order.Amount);
        Assert.Equal(PaymentMethod.Cash, order.Method);
        Assert.Equal("PagaFacil", order.ProviderName);
        Assert.Equal(OrderStatus.Creating, order.Status);
        Assert.Equal(products, order.Products);
        Assert.Equal(Now, order.CreatedAt);
        Assert.Null(order.ProviderOrderId);
        Assert.Empty(order.Fees);
        Assert.Empty(order.Taxes);
    }

    [Fact]
    public void Amount_is_rounded_to_two_decimals()
    {
        Assert.Equal(10.01m, Order.CalculateAmount([new("A", 10.005m)]));
    }

    [Fact]
    public void No_products_is_invalid()
    {
        Assert.Throws<InvalidOrderException>(() => Order.CalculateAmount([]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Non_positive_unit_price_is_invalid(int unitPrice)
    {
        Assert.Throws<InvalidOrderException>(() => Order.CalculateAmount([new("A", 100m), new("B", unitPrice)]));
    }

    [Fact]
    public void Amount_that_rounds_to_zero_is_invalid()
    {
        Assert.Throws<InvalidOrderException>(() => Order.CalculateAmount([new("A", 0.001m)]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Product_without_name_is_invalid(string name)
    {
        Assert.Throws<InvalidOrderException>(() => Order.CalculateAmount([new(name, 100m)]));
    }

    [Fact]
    public void Create_applies_the_same_validation()
    {
        Assert.Throws<InvalidOrderException>(() => Order.Create(1, PaymentMethod.Card, [], "PagaFacil", Now));
    }
}
