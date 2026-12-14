using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.UnitTests.Fakes;

namespace Payments.UnitTests.Application;

public class ProviderRegistryTests
{
    private static readonly IFeePolicy PagaFacilPolicy = new PagaFacilFeePolicy();
    private static readonly IFeePolicy CazaPagosPolicy = new CazaPagosFeePolicy();

    [Fact]
    public void Returns_the_provider_by_name()
    {
        var caza = new FakePaymentProvider("CazaPagos");
        var registry = new ProviderRegistry([PagaFacilPolicy, CazaPagosPolicy], [new FakePaymentProvider("PagaFacil"), caza]);

        Assert.Same(caza, registry.Get("CazaPagos"));
    }

    [Fact]
    public void A_fee_policy_without_its_provider_fails_at_startup()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ProviderRegistry([PagaFacilPolicy, CazaPagosPolicy], [new FakePaymentProvider("PagaFacil")]));

        Assert.Contains("CazaPagos", ex.Message);
    }

    [Fact]
    public void A_provider_without_its_fee_policy_fails_at_startup()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ProviderRegistry([PagaFacilPolicy], [new FakePaymentProvider("PagaFacil"), new FakePaymentProvider("Other")]));

        Assert.Contains("Other", ex.Message);
    }

    [Fact]
    public void Two_providers_with_the_same_name_fail_at_startup()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ProviderRegistry([PagaFacilPolicy], [new FakePaymentProvider("PagaFacil"), new FakePaymentProvider("PagaFacil")]));
    }

    [Fact]
    public void Unknown_name_throws()
    {
        var registry = new ProviderRegistry([PagaFacilPolicy], [new FakePaymentProvider("PagaFacil")]);

        Assert.Throws<KeyNotFoundException>(() => registry.Get("Nope"));
    }
}
