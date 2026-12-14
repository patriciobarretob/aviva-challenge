using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Fees;
using Payments.Infrastructure.Providers;

namespace Payments.UnitTests.Infrastructure.Providers;

/// <summary>
/// El pipeline real (AddProviderHttpClient) sobre un handler falso, con tiempos cortos.
/// Cuenta cuántas veces llega cada request al proveedor.
/// </summary>
public sealed class ProviderResilienceTests : IDisposable
{
    public const string Order = """
        { "orderId": "p-1", "status": "Pending", "method": "Cash",
          "fees": [ { "name": "Sales Commision", "amount": 15 } ],
          "products": [ { "name": "A", "unitPrice": 10 } ] }
        """;

    // Tiempos cortos y un circuito que casi no se abre, para probar los reintentos sin que interfiera.
    public static readonly ProviderResilienceOptions Fast = new()
    {
        TotalTimeout = TimeSpan.FromSeconds(5),
        AttemptTimeout = TimeSpan.FromMilliseconds(200),
        MaxRetries = 2,
        RetryBaseDelay = TimeSpan.FromMilliseconds(1),
        FailureRatio = 0.5,
        MinimumThroughput = 100,
        SamplingDuration = TimeSpan.FromSeconds(30),
        BreakDuration = TimeSpan.FromSeconds(30),
    };

    // El mismo, pero el circuito se abre con 2 fallas: para probar el circuit breaker.
    public static readonly ProviderResilienceOptions EagerCircuit = new()
    {
        TotalTimeout = Fast.TotalTimeout,
        AttemptTimeout = Fast.AttemptTimeout,
        MaxRetries = Fast.MaxRetries,
        RetryBaseDelay = Fast.RetryBaseDelay,
        FailureRatio = Fast.FailureRatio,
        MinimumThroughput = 2,
        SamplingDuration = Fast.SamplingDuration,
        BreakDuration = Fast.BreakDuration,
    };

    private readonly StubHttpHandler _pagaFacilHttp = new();
    private readonly StubHttpHandler _cazaPagosHttp = new();
    private ServiceProvider _services = null!;
    private PagaFacilProvider _pagaFacil = null!;
    private CazaPagosProvider _cazaPagos = null!;

    public ProviderResilienceTests() => Build(Fast);

    private void Build(ProviderResilienceOptions options)
    {
        _services?.Dispose();
        var services = new ServiceCollection();
        var url = new Uri("https://provider.test/");
        services.AddProviderHttpClient(PagaFacilFeePolicy.Name, url, "test-key", options).ConfigurePrimaryHttpMessageHandler(() => _pagaFacilHttp);
        services.AddProviderHttpClient(CazaPagosFeePolicy.Name, url, "test-key", options).ConfigurePrimaryHttpMessageHandler(() => _cazaPagosHttp);
        _services = services.BuildServiceProvider();
        var factory = _services.GetRequiredService<IHttpClientFactory>();
        _pagaFacil = new PagaFacilProvider(factory);
        _cazaPagos = new CazaPagosProvider(factory);
    }

    public void Dispose() => _services.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Responde en orden; la última respuesta se repite.</summary>
    private static void Sequence(StubHttpHandler http, params Func<HttpResponseMessage>[] responses)
    {
        var next = 0;
        http.Respond = (_, _) => Task.FromResult(responses[Math.Min(next++, responses.Length - 1)]());
    }

    private static void Always(StubHttpHandler http, HttpStatusCode status) => Sequence(http, () => Json("{}", status));

    private static void Slow(StubHttpHandler http) => http.Respond = async (_, ct) =>
    {
        await Task.Delay(Timeout.Infinite, ct);
        return Json(Order);
    };

    private Task CreateAtPagaFacil() => _pagaFacil.CreateAsync(PaymentMethod.Cash, [new Product("A", 10m)], Ct);

    [Fact]
    public async Task Get_retries_a_500_and_returns_the_next_success()
    {
        Sequence(_pagaFacilHttp, () => Json("{}", HttpStatusCode.InternalServerError), () => Json(Order));

        var order = await _pagaFacil.GetAsync("p-1", Ct);

        Assert.Equal("p-1", order!.Id);
        Assert.Equal(2, _pagaFacilHttp.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public async Task Get_gives_up_after_two_retries(HttpStatusCode status)
    {
        Always(_pagaFacilHttp, status);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => _pagaFacil.ListAsync(Ct));

        Assert.True(ex.RequestSent);
        Assert.Equal(3, _pagaFacilHttp.Requests.Count);
    }

    [Fact]
    public async Task Get_retries_a_connection_error()
    {
        var first = true;
        _pagaFacilHttp.Respond = (_, _) =>
        {
            if (first)
            {
                first = false;
                throw new HttpRequestException(HttpRequestError.ConnectionError, "refused");
            }

            return Task.FromResult(Json($"[{Order}]"));
        };

        Assert.Single(await _pagaFacil.ListAsync(Ct));
        Assert.Equal(2, _pagaFacilHttp.Requests.Count);
    }

    [Fact]
    public async Task A_4xx_is_never_retried()
    {
        Always(_pagaFacilHttp, HttpStatusCode.BadRequest);

        await Assert.ThrowsAsync<ProviderRejectedException>(() => _pagaFacil.ListAsync(Ct));

        Assert.Single(_pagaFacilHttp.Requests);
    }

    [Fact]
    public async Task A_404_on_get_is_not_retried()
    {
        Always(_pagaFacilHttp, HttpStatusCode.NotFound);

        Assert.Null(await _pagaFacil.GetAsync("p-1", Ct));
        Assert.Single(_pagaFacilHttp.Requests);
    }

    [Fact]
    public async Task Pay_and_cancel_are_retried()
    {
        Sequence(_pagaFacilHttp, () => Json("{}", HttpStatusCode.InternalServerError), () => new HttpResponseMessage(HttpStatusCode.OK));
        await _pagaFacil.PayAsync("p-1", Ct);
        Assert.Equal(2, _pagaFacilHttp.Requests.Count);

        Sequence(_cazaPagosHttp, () => Json("{}", HttpStatusCode.BadGateway), () => new HttpResponseMessage(HttpStatusCode.OK));
        await _cazaPagos.CancelAsync("c-1", Ct);
        Assert.Equal(2, _cazaPagosHttp.Requests.Count);
    }

    [Fact]
    public async Task Create_is_not_retried_after_a_500()
    {
        Always(_pagaFacilHttp, HttpStatusCode.InternalServerError);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);

        Assert.True(ex.RequestSent);
        Assert.Single(_pagaFacilHttp.Requests);
    }

    [Fact]
    public async Task Create_is_not_retried_after_a_timeout()
    {
        Slow(_pagaFacilHttp);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);

        Assert.True(ex.RequestSent);
        Assert.Single(_pagaFacilHttp.Requests);
    }

    [Fact]
    public async Task Create_is_not_retried_after_a_connection_error()
    {
        _pagaFacilHttp.Throw(new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);

        Assert.False(ex.RequestSent);
        Assert.Single(_pagaFacilHttp.Requests);
    }

    [Fact]
    public async Task A_slow_attempt_times_out_and_is_retried()
    {
        Slow(_pagaFacilHttp);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(() => _pagaFacil.ListAsync(Ct));

        Assert.True(ex.RequestSent);
        Assert.Equal(3, _pagaFacilHttp.Requests.Count);
    }

    [Fact]
    public async Task An_open_circuit_rejects_without_sending()
    {
        Build(EagerCircuit);
        Always(_pagaFacilHttp, HttpStatusCode.InternalServerError);
        await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);
        await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);

        var ex = await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);

        Assert.False(ex.RequestSent);
        Assert.Equal(2, _pagaFacilHttp.Requests.Count);
    }

    [Fact]
    public async Task The_circuit_is_per_provider()
    {
        Build(EagerCircuit);
        Always(_pagaFacilHttp, HttpStatusCode.InternalServerError);
        await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);
        await Assert.ThrowsAsync<ProviderUnavailableException>(CreateAtPagaFacil);
        Sequence(_cazaPagosHttp, () => Json("[]"));

        await _cazaPagos.ListAsync(Ct);

        Assert.Single(_cazaPagosHttp.Requests);
    }

    [Fact]
    public async Task Rejections_do_not_open_the_circuit()
    {
        Build(EagerCircuit);
        Always(_pagaFacilHttp, HttpStatusCode.BadRequest);
        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<ProviderRejectedException>(CreateAtPagaFacil);
        }

        await Assert.ThrowsAsync<ProviderRejectedException>(CreateAtPagaFacil);

        Assert.Equal(5, _pagaFacilHttp.Requests.Count);
    }

    [Fact]
    public async Task Cancellation_by_the_caller_is_not_retried_or_translated()
    {
        using var cts = new CancellationTokenSource();
        _pagaFacilHttp.Respond = async (_, ct) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            return Json(Order);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _pagaFacil.ListAsync(cts.Token));

        Assert.Single(_pagaFacilHttp.Requests);
    }
}
