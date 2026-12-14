namespace Payments.Application.Providers;

public abstract class ProviderException(string providerName, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public string ProviderName { get; } = providerName;
}

/// <summary>
/// El proveedor respondió con un 4xx: rechazó la operación de forma definitiva.
/// Nunca se reintenta. En un create deja la orden en Failed.
/// </summary>
public sealed class ProviderRejectedException(string providerName, int statusCode, string? detail = null)
    : ProviderException(providerName, $"{providerName} rejected the request with status {statusCode}.")
{
    public int StatusCode { get; } = statusCode;
    public string? Detail { get; } = detail;
}

/// <summary>
/// No hubo respuesta clara: timeout, error de red, 5xx o circuito abierto.
/// En un create deja la orden en Unknown; en pay o cancel la orden queda como estaba.
/// </summary>
public sealed class ProviderUnavailableException(string providerName, string reason, Exception? inner = null)
    : ProviderException(providerName, $"{providerName} is unavailable: {reason}", inner);
