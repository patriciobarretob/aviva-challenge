using System.Net;
using System.Text;
using Payments.Infrastructure.Providers;

namespace Payments.UnitTests.Infrastructure.Providers;

/// <summary>Una request tal como salió, con el body ya leído (el HttpRequestMessage se descarta después).</summary>
public sealed record SentRequest(HttpMethod Method, string PathAndQuery, string? ApiKey, string? Body);

/// <summary>Handler falso: graba cada request y responde lo que el test configure.</summary>
public sealed class StubHttpHandler : HttpMessageHandler
{
    public List<SentRequest> Requests { get; } = [];

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

    public void RespondJson(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        Respond = (_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });

    public void Throw(Exception ex) => Respond = (_, _) => Task.FromException<HttpResponseMessage>(ex);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        var key = request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null;
        Requests.Add(new SentRequest(request.Method, request.RequestUri!.PathAndQuery, key, body));
        return await Respond(request, ct);
    }
}

/// <summary>
/// Entrega HttpClients sobre el handler falso, configurados con el mismo ProviderHttpClientConfig
/// que usa la app real. Así los tests cubren también el header y la URL base.
/// </summary>
public sealed class StubHttpClientFactory(StubHttpHandler handler, TimeSpan? timeout = null) : IHttpClientFactory
{
    public const string ApiKey = "test-key";

    public HttpClient CreateClient(string name)
    {
        var client = new HttpClient(handler, disposeHandler: false);
        ProviderHttpClientConfig.Apply(client, new Uri("https://provider.test/"), ApiKey, timeout ?? TimeSpan.FromSeconds(5));
        return client;
    }
}
