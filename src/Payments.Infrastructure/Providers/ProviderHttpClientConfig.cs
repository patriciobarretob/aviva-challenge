namespace Payments.Infrastructure.Providers;

/// <summary>Configuración común del HttpClient de un proveedor. La usan el registro en DI y los tests.</summary>
public static class ProviderHttpClientConfig
{
    public const string ApiKeyHeader = "x-api-key";

    public static void Apply(HttpClient client, Uri baseUrl, string apiKey, TimeSpan timeout)
    {
        client.BaseAddress = baseUrl;
        client.Timeout = timeout;
        client.DefaultRequestHeaders.Add(ApiKeyHeader, apiKey);
    }
}
