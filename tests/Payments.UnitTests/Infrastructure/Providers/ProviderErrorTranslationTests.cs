using System.Net;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Infrastructure.Providers;

namespace Payments.UnitTests.Infrastructure.Providers;

/// <summary>
/// Cómo se traducen las fallas HTTP. Es la parte que decide si un create queda Failed, Unknown
/// o puede probar con otro proveedor, así que se prueba sobre cada operación que lo necesita.
/// </summary>
public class ProviderErrorTranslationTests
{
    private readonly StubHttpHandler _http = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PagaFacilProvider Provider(TimeSpan? timeout = null) => new(new StubHttpClientFactory(_http, timeout));

    private Task Create(PagaFacilProvider provider, CancellationToken? ct = null) =>
        provider.CreateAsync(PaymentMethod.Cash, [new Product("A", 10m)], ct ?? Ct);

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task A_4xx_is_a_rejection(HttpStatusCode status)
    {
        _http.RespondJson("""{ "message": "nope" }""", status);

        var ex = await Assert.ThrowsAsync<ProviderRejectedException>(() => Create(Provider()));

        Assert.Equal((int)status, ex.StatusCode);
        Assert.Equal(PagaFacilFeePolicy.Name, ex.ProviderName);
    }

    [Fact]
    public async Task A_404_on_pay_is_a_rejection()
    {
        _http.RespondJson("{}", HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<ProviderRejectedException>(() => Provider().PayAsync("x", Ct));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public async Task A_5xx_429_or_408_is_unavailable_after_sending(HttpStatusCode status)
    {
        _http.RespondJson("""{ "message": "Order not found" }""", status);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Create(Provider()));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task Order_not_found_as_500_on_get_is_unavailable_not_null()
    {
        // Así responden los proveedores reales a un id desconocido. Decisión: se trata como cualquier 500.
        _http.RespondJson("""{ "message": "Order not found" }""", HttpStatusCode.InternalServerError);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Provider().GetAsync("x", Ct));

        Assert.True(ex.RequestSent);
    }

    [Theory]
    [InlineData(HttpRequestError.ConnectionError)]
    [InlineData(HttpRequestError.NameResolutionError)]
    public async Task Connection_refused_or_DNS_failure_is_unavailable_without_sending(HttpRequestError error)
    {
        _http.Throw(new HttpRequestException(error, "no connection"));

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Create(Provider()));

        Assert.False(ex.RequestSent);
    }

    [Theory]
    [InlineData(HttpRequestError.ResponseEnded)]
    [InlineData(HttpRequestError.Unknown)]
    public async Task Other_network_errors_count_as_sent(HttpRequestError error)
    {
        _http.Throw(new HttpRequestException(error, "broken"));

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Create(Provider()));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task A_timeout_is_unavailable_after_sending()
    {
        _http.Respond = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Create(Provider(TimeSpan.FromMilliseconds(50))));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_translated()
    {
        using var cts = new CancellationTokenSource();
        _http.Respond = async (_, ct) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create(Provider(), cts.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "orderId": "x", "status": "Weird", "method": "Cash" }""")]
    [InlineData("""{ "orderId": null, "status": "Pending", "method": "Cash" }""")]
    [InlineData("null")]
    public async Task An_unreadable_response_is_unavailable_after_sending(string json)
    {
        _http.RespondJson(json);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => Create(Provider()));

        Assert.True(ex.RequestSent);
    }

    [Fact]
    public async Task Errors_never_carry_the_response_body()
    {
        // Los proveedores devuelven la api key en createdBy: un body nunca termina en un mensaje o log.
        _http.RespondJson("""{ "createdBy": "secret-key" }""", HttpStatusCode.BadRequest);

        var ex = await Assert.ThrowsAsync<ProviderRejectedException>(() => Create(Provider()));

        Assert.DoesNotContain("secret-key", ex.ToString());
        Assert.DoesNotContain("secret-key", ex.Detail ?? string.Empty);
    }
}
