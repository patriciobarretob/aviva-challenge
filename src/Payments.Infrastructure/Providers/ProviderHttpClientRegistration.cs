using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Payments.Infrastructure.Providers;

public static class ProviderHttpClientRegistration
{
    /// <summary>
    /// Registra el HttpClient con nombre de un proveedor con su pipeline de resiliencia. La app y
    /// los tests usan este mismo método, así los tests prueban la configuración real.
    /// Orden, de afuera hacia adentro: timeout total, retry, circuit breaker, timeout por intento.
    /// Un solo pipeline por proveedor, así el circuito es uno para todas sus operaciones.
    /// </summary>
    public static IHttpClientBuilder AddProviderHttpClient(
        this IServiceCollection services, string providerName, Uri baseUrl, string apiKey, ProviderResilienceOptions options)
    {
        // El timeout del HttpClient queda por encima del total: el que corta es el pipeline.
        var builder = services.AddHttpClient(providerName, client =>
            ProviderHttpClientConfig.Apply(client, baseUrl, apiKey, options.TotalTimeout + TimeSpan.FromSeconds(1)));

        builder.AddResilienceHandler("provider", pipeline =>
        {
            pipeline.AddTimeout(options.TotalTimeout);

            // Por defecto reintenta error de red, timeout de un intento, 5xx, 408 y 429 (respetando
            // Retry-After). Nunca otro 4xx. Nunca un POST: el create no tiene clave de idempotencia
            // en el proveedor y reintentarlo podría duplicar la orden. GET y PUT (pay, cancel) son
            // idempotentes según el probe.
            var retry = new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = options.MaxRetries,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = options.RetryBaseDelay,
            };
            retry.DisableFor(HttpMethod.Post);
            pipeline.AddRetry(retry);

            // Cuenta las mismas fallas transitorias que el retry; un 4xx no abre el circuito.
            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = options.FailureRatio,
                MinimumThroughput = options.MinimumThroughput,
                SamplingDuration = options.SamplingDuration,
                BreakDuration = options.BreakDuration,
            });

            pipeline.AddTimeout(options.AttemptTimeout);
        });

        return builder;
    }
}
