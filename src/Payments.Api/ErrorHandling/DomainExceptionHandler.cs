using Microsoft.AspNetCore.Diagnostics;
using Payments.Application.Idempotency;
using Payments.Application.Providers;
using Payments.Domain;

namespace Payments.Api.ErrorHandling;

/// <summary>
/// Traduce las excepciones conocidas a ProblemDetails con su código HTTP, así los controllers
/// no necesitan try/catch. Cualquier otra excepción sigue al manejador por defecto (500).
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            InvalidOrderException => (StatusCodes.Status400BadRequest, "Invalid order"),
            NoProviderForMethodException => (StatusCodes.Status422UnprocessableEntity, "No provider supports this payment method"),
            InvalidTransitionException => (StatusCodes.Status409Conflict, "Invalid order transition"),
            IdempotencyConflictException => (StatusCodes.Status409Conflict, "Idempotency key reused with a different payload"),
            ProviderRejectedException => (StatusCodes.Status502BadGateway, "Payment provider rejected the request"),
            ProviderUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Payment provider unavailable"),
            _ => (0, string.Empty),
        };

        if (status == 0)
        {
            return false;
        }

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title, Detail = exception.Message },
        });
    }
}
