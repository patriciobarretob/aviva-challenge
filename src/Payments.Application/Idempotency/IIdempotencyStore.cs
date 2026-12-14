namespace Payments.Application.Idempotency;

public interface IIdempotencyStore
{
    /// <summary>
    /// Ejecuta <paramref name="factory"/> una sola vez por key y devuelve su resultado (el id de la orden)
    /// a todas las llamadas con esa key, incluidas las concurrentes. Si la key ya existe con otro
    /// fingerprint, lanza <see cref="IdempotencyConflictException"/>. Si la factory falla, la key se libera.
    /// </summary>
    Task<int> GetOrCreateAsync(string key, string fingerprint, Func<Task<int>> factory);
}

/// <summary>Misma Idempotency-Key con un payload distinto. Se traduce a 409.</summary>
public sealed class IdempotencyConflictException(string key)
    : Exception($"Idempotency key '{key}' was already used with a different payload.")
{
    public string Key { get; } = key;
}
