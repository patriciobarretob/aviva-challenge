using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Domain.Orders;
using Payments.Infrastructure.Providers;

namespace Payments.IntegrationTests;

/// <summary>
/// Tests opt-in contra los proveedores reales. Se saltan si PROVIDER_API_KEY no está en el entorno.
/// Crean órdenes reales en los proveedores. Para correrlos:
///   set -a; . ./.env; set +a; dotnet test --filter RealProvidersTests
/// </summary>
public class RealProvidersTests
{
    private static readonly string? ApiKey = Environment.GetEnvironmentVariable("PROVIDER_API_KEY");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class RealHttpClientFactory : IHttpClientFactory
    {
        private static readonly Dictionary<string, Uri> BaseUrls = new()
        {
            [PagaFacilFeePolicy.Name] = new("https://app-paga-chg-aviva.azurewebsites.net/"),
            [CazaPagosFeePolicy.Name] = new("https://app-caza-chg-aviva.azurewebsites.net/"),
        };

        public HttpClient CreateClient(string name)
        {
            var client = new HttpClient();
            ProviderHttpClientConfig.Apply(client, BaseUrls[name], ApiKey!, TimeSpan.FromSeconds(30));
            return client;
        }
    }

    private static void SkipWithoutKey() =>
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ApiKey), "PROVIDER_API_KEY is not set; real provider tests are opt-in.");

    [Fact]
    public async Task PagaFacil_create_get_list_and_pay()
    {
        SkipWithoutKey();
        var provider = new PagaFacilProvider(new RealHttpClientFactory());

        var created = await provider.CreateAsync(PaymentMethod.Cash, [new Product("Integration test", 100m)], Ct);
        Assert.Equal(ProviderOrderStatus.Pending, created.Status);
        Assert.Equal([new OrderFee("Sales Commision", 15.00m)], created.Fees);

        var listed = await provider.ListAsync(Ct);
        Assert.Contains(listed, o => o.Id == created.Id && o.Method == PaymentMethod.Cash);

        await provider.PayAsync(created.Id, Ct);
        await provider.PayAsync(created.Id, Ct); // repetir es seguro (probe)
        var paid = await provider.GetAsync(created.Id, Ct);
        Assert.Equal(ProviderOrderStatus.Paid, paid!.Status);
    }

    [Fact]
    public async Task CazaPagos_create_with_card_and_cancel()
    {
        SkipWithoutKey();
        var provider = new CazaPagosProvider(new RealHttpClientFactory());

        var created = await provider.CreateAsync(PaymentMethod.Card, [new Product("Integration test", 1200m)], Ct);
        Assert.Equal(PaymentMethod.Card, created.Method);
        Assert.Equal([new OrderFee("Sales Commision", 24.00m)], created.Fees);
        Assert.Equal("IVA", Assert.Single(created.Taxes).Name);

        await provider.CancelAsync(created.Id, Ct);
        var cancelled = await provider.GetAsync(created.Id, Ct);
        Assert.Equal(ProviderOrderStatus.Cancelled, cancelled!.Status);
    }

    [Fact]
    public async Task Unknown_id_is_a_500_so_it_reads_as_unavailable()
    {
        SkipWithoutKey();
        var provider = new CazaPagosProvider(new RealHttpClientFactory());

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => provider.GetAsync("does-not-exist", Ct));

        Assert.True(ex.RequestSent);
    }

    /// <summary>Cross check: la tabla local contra el Quote de CazaPagos en cada borde de tramo.</summary>
    [Theory]
    [InlineData(PaymentMethod.Card, "0.01")]
    [InlineData(PaymentMethod.Card, "1500")]
    [InlineData(PaymentMethod.Card, "1500.01")]
    [InlineData(PaymentMethod.Card, "5000")]
    [InlineData(PaymentMethod.Card, "5000.01")]
    [InlineData(PaymentMethod.Transfer, "0.01")]
    [InlineData(PaymentMethod.Transfer, "500")]
    [InlineData(PaymentMethod.Transfer, "500.01")]
    [InlineData(PaymentMethod.Transfer, "1000")]
    [InlineData(PaymentMethod.Transfer, "1000.01")]
    public async Task CazaPagos_quote_matches_the_local_fee_table(PaymentMethod method, string amountText)
    {
        SkipWithoutKey();
        var amount = decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture);
        var provider = new CazaPagosProvider(new RealHttpClientFactory());

        var quote = await provider.QuoteAsync(method, [new Product("Quote", amount)], Ct);

        Assert.Equal(new CazaPagosFeePolicy().CalculateFee(amount, method), quote.Fees.Sum(f => f.Amount));
    }
}
