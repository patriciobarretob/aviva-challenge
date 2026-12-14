using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Payments.Application.Providers;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Payments.Infrastructure.Providers;

/// <summary>
/// Envía requests a un proveedor y traduce cada falla a ProviderRejectedException o
/// ProviderUnavailableException. Es el único lugar que decide si la request llegó a salir.
/// Nunca copia el body de una respuesta a una excepción o a un log: los proveedores devuelven
/// la api key en "createdBy".
/// </summary>
internal sealed class ProviderHttpClient(IHttpClientFactory factory, string providerName)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        // Los proveedores usan enums como texto. Un valor desconocido hace fallar la lectura.
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>Envía, lee el JSON como TDto y lo traduce con map. Si map falla, la respuesta es ilegible.</summary>
    public async Task<TResult> SendAsync<TDto, TResult>(
        HttpMethod method, string path, object? body, Func<TDto, TResult> map, CancellationToken ct)
    {
        using var response = await SendCoreAsync(method, path, body, ct);
        return await ReadAsync(response, map, ct);
    }

    /// <summary>Como SendAsync, pero un 404 devuelve null en vez de un rechazo.</summary>
    public async Task<TResult?> SendOrNullOn404Async<TDto, TResult>(
        HttpMethod method, string path, Func<TDto, TResult> map, CancellationToken ct)
        where TResult : class
    {
        using var response = await SendCoreAsync(method, path, body: null, ct, allowNotFound: true);
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync(response, map, ct);
    }

    public async Task SendAsync(HttpMethod method, string path, CancellationToken ct)
    {
        using var response = await SendCoreAsync(method, path, body: null, ct);
    }

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method, string path, object? body, CancellationToken ct, bool allowNotFound = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        HttpResponseMessage response;
        try
        {
            response = await factory.CreateClient(providerName).SendAsync(request, ct);
        }
        catch (BrokenCircuitException ex)
        {
            // Circuito abierto: el pipeline rechazó la request sin enviarla. Para un create es exacto
            // (nunca se reintenta, así que no hubo intentos previos). En un GET o PUT el circuito puede
            // abrirse entre reintentos ya enviados, pero ahí RequestSent no se usa.
            throw new ProviderUnavailableException(providerName, "circuit open", ex, requestSent: false);
        }
        catch (TimeoutRejectedException ex)
        {
            // Timeout del pipeline (por intento o total): la request salió y no hubo respuesta a tiempo.
            throw new ProviderUnavailableException(providerName, "timeout", ex);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            // No se pudo conectar: la request nunca salió y el proveedor seguro no hizo nada.
            throw new ProviderUnavailableException(providerName, "could not connect", ex, requestSent: false);
        }
        catch (HttpRequestException ex)
        {
            // La conexión se cortó a mitad de camino: el proveedor pudo haber recibido la request.
            throw new ProviderUnavailableException(providerName, "network error", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Timeout del HttpClient (la cancelación del caller, en cambio, se propaga tal cual).
            throw new ProviderUnavailableException(providerName, "timeout", ex);
        }

        var status = (int)response.StatusCode;
        if (response.IsSuccessStatusCode || (allowNotFound && response.StatusCode == HttpStatusCode.NotFound))
        {
            return response;
        }

        response.Dispose();

        // 408 y 429 son 4xx pero no son un "no" definitivo: se tratan como no disponible.
        if (status >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
        {
            throw new ProviderUnavailableException(providerName, $"status {status}");
        }

        throw new ProviderRejectedException(providerName, status);
    }

    private async Task<TResult> ReadAsync<TDto, TResult>(HttpResponseMessage response, Func<TDto, TResult> map, CancellationToken ct)
    {
        try
        {
            var dto = await response.Content.ReadFromJsonAsync<TDto>(Json, ct)
                ?? throw new JsonException("Empty response body.");
            return map(dto);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // Respondió 2xx pero no entendemos qué. Para un create, la orden pudo crearse: queda Unknown.
            throw new ProviderUnavailableException(providerName, "unreadable response", ex);
        }
    }
}
