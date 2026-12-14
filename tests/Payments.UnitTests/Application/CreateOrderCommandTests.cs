using Payments.Application.Orders;
using Payments.Domain;

namespace Payments.UnitTests.Application;

public class CreateOrderCommandTests
{
    private static CreateOrderCommand Command(PaymentMethod method, params Product[] products) => new(method, products);

    [Fact]
    public void Same_payload_has_the_same_fingerprint_even_with_trailing_zeros()
    {
        var a = Command(PaymentMethod.Cash, new Product("Laptop", 2221m));
        var b = Command(PaymentMethod.Cash, new Product("Laptop", 2221.00m));

        Assert.Equal(a.Fingerprint(), b.Fingerprint());
    }

    [Fact]
    public void A_different_method_changes_the_fingerprint()
    {
        Assert.NotEqual(
            Command(PaymentMethod.Cash, new Product("Laptop", 100m)).Fingerprint(),
            Command(PaymentMethod.Card, new Product("Laptop", 100m)).Fingerprint());
    }

    [Fact]
    public void A_different_product_changes_the_fingerprint()
    {
        Assert.NotEqual(
            Command(PaymentMethod.Cash, new Product("Laptop", 100m)).Fingerprint(),
            Command(PaymentMethod.Cash, new Product("Laptop", 100.01m)).Fingerprint());
        Assert.NotEqual(
            Command(PaymentMethod.Cash, new Product("Laptop", 100m)).Fingerprint(),
            Command(PaymentMethod.Cash, new Product("Laptop X", 100m)).Fingerprint());
    }

    [Fact]
    public void Names_with_separators_cannot_collide()
    {
        // Sin escapar, "a|b" + "c" y "a" + "b|c" podrían dar el mismo texto.
        Assert.NotEqual(
            Command(PaymentMethod.Cash, new Product("a|b", 1m), new Product("c", 1m)).Fingerprint(),
            Command(PaymentMethod.Cash, new Product("a", 1m), new Product("b|c", 1m)).Fingerprint());
    }

    [Fact]
    public void Null_products_do_not_break_the_fingerprint()
    {
        // La validación (400) ocurre después, dentro de la creación; el fingerprint no debe lanzar antes.
        var command = new CreateOrderCommand(PaymentMethod.Cash, null!);

        Assert.NotNull(command.Fingerprint());
    }
}
