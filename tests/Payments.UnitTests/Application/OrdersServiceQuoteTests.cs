using Payments.Domain;
using Payments.Domain.Fees;
using Payments.UnitTests.Fakes;

namespace Payments.UnitTests.Application;

public class OrdersServiceQuoteTests
{
    private readonly OrdersServiceFixture _f = new();

    [Fact]
    public void Quote_returns_the_amount_and_every_supporting_provider_cheapest_first()
    {
        var quote = _f.Service.Quote(OrdersServiceFixture.Command(PaymentMethod.Card, 2221m, 1200m));

        Assert.Equal(3421m, quote.Amount);
        Assert.Equal([new ProviderQuote("PagaFacil", 34.21m), new ProviderQuote("CazaPagos", 51.32m)], quote.Ranking);
    }

    [Fact]
    public void Quote_only_lists_providers_that_support_the_method()
    {
        var quote = _f.Service.Quote(OrdersServiceFixture.Command(PaymentMethod.Transfer, 700m));

        Assert.Equal([new ProviderQuote("CazaPagos", 17.50m)], quote.Ranking);
    }

    [Fact]
    public void Quote_does_not_call_providers_or_store_anything()
    {
        _f.Service.Quote(OrdersServiceFixture.Command(PaymentMethod.Cash, 100m));

        Assert.Equal(0, _f.PagaFacil.CreateCalls);
        Assert.Empty(_f.Service.List());
    }

    [Fact]
    public void Quote_validates_like_create()
    {
        Assert.Throws<InvalidOrderException>(() => _f.Service.Quote(OrdersServiceFixture.Command(PaymentMethod.Cash, 0m)));
    }
}
