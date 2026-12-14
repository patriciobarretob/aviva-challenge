using Payments.Domain;
using Payments.Domain.Fees;

namespace Payments.UnitTests.Domain;

public class ProviderSelectorTests
{
    private static readonly IFeePolicy PagaFacil = new PagaFacilFeePolicy();
    private static readonly IFeePolicy CazaPagos = new CazaPagosFeePolicy();

    private readonly ProviderSelector _selector = new([PagaFacil, CazaPagos]);

    public static TheoryData<decimal, PaymentMethod, string, decimal> CheapestCases => new()
    {
        { 1000m, PaymentMethod.Card, "PagaFacil", 10.00m },     // 10.00 vs 20.00
        { 5000m, PaymentMethod.Card, "PagaFacil", 50.00m },     // 50.00 vs 75.00
        { 5000.01m, PaymentMethod.Card, "CazaPagos", 25.00m },  // 50.00 vs 25.00
        { 3421m, PaymentMethod.Cash, "PagaFacil", 15.00m },     // solo PagaFacil
        { 3421m, PaymentMethod.Transfer, "CazaPagos", 68.42m }, // solo CazaPagos
    };

    [Theory]
    [MemberData(nameof(CheapestCases))]
    public void Picks_the_lowest_fee_among_providers_that_support_the_method(
        decimal amount, PaymentMethod method, string expectedProvider, decimal expectedFee)
    {
        var quote = _selector.SelectCheapest(amount, method);

        Assert.Equal(expectedProvider, quote.ProviderName);
        Assert.Equal(expectedFee, quote.Fee);
    }

    [Fact]
    public void Tie_on_rounded_fee_goes_to_the_first_registered_provider()
    {
        // Card 0.01: PagaFacil 0.0001 y CazaPagos 0.0002 redondean ambos a 0.00.
        var pagaFirst = new ProviderSelector([PagaFacil, CazaPagos]).SelectCheapest(0.01m, PaymentMethod.Card);
        var cazaFirst = new ProviderSelector([CazaPagos, PagaFacil]).SelectCheapest(0.01m, PaymentMethod.Card);

        Assert.Equal("PagaFacil", pagaFirst.ProviderName);
        Assert.Equal("CazaPagos", cazaFirst.ProviderName);
        Assert.Equal(0.00m, pagaFirst.Fee);
    }

    [Fact]
    public void No_provider_for_the_method_throws()
    {
        var selector = new ProviderSelector([PagaFacil]);

        var ex = Assert.Throws<NoProviderForMethodException>(() => selector.SelectCheapest(100m, PaymentMethod.Transfer));
        Assert.Equal(PaymentMethod.Transfer, ex.Method);
    }

    [Fact]
    public void No_providers_registered_throws()
    {
        var selector = new ProviderSelector([]);

        Assert.Throws<NoProviderForMethodException>(() => selector.SelectCheapest(100m, PaymentMethod.Card));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_amount_throws(int amount)
    {
        Assert.Throws<InvalidOrderException>(() => _selector.SelectCheapest(amount, PaymentMethod.Card));
    }
}
