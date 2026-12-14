namespace Payments.Infrastructure.Providers;

/// <summary>
/// Parámetros del pipeline de resiliencia de cada proveedor (sección Providers:Resilience).
/// Los valores por defecto son un punto de partida para la latencia vista en el probe
/// (0.2 a 0.9 s), no números medidos ni ajustados con carga.
/// </summary>
public sealed class ProviderResilienceOptions
{
    /// <summary>Tope de toda la operación, reintentos incluidos.</summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public int MaxRetries { get; init; } = 2;

    /// <summary>Primer delay del backoff exponencial (con jitter).</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromMilliseconds(200);

    public double FailureRatio { get; init; } = 0.5;

    public int MinimumThroughput { get; init; } = 10;

    public TimeSpan SamplingDuration { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan BreakDuration { get; init; } = TimeSpan.FromSeconds(15);
}
