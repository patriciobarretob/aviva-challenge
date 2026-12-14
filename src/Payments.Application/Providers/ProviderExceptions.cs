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
/// RequestSent indica si la request llegó a salir. Si no salió (circuito abierto, conexión
/// rechazada, DNS), el proveedor seguro no hizo nada y el create puede probar con el siguiente.
/// Si salió, en un create la orden queda Unknown; en pay o cancel queda como estaba.
/// </summary>
public sealed class ProviderUnavailableException(string providerName, string reason, Exception? inner = null, bool requestSent = true)
    : ProviderException(providerName, $"{providerName} is unavailable: {reason}", inner)
{
    public bool RequestSent { get; } = requestSent;
}
