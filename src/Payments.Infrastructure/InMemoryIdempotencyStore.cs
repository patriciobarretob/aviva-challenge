using System.Collections.Concurrent;
using Payments.Application.Idempotency;

namespace Payments.Infrastructure;

/// <summary>
/// Guarda, por Idempotency-Key, el fingerprint del payload y la tarea que crea la orden.
/// GetOrAdd con un Lazy garantiza que, si llegan varias requests con la misma key al mismo
/// tiempo, solo una ejecuta la creación y las demás esperan la misma tarea.
/// Se registra como singleton.
/// </summary>
public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private sealed record Entry(string Fingerprint, Lazy<Task<int>> Result);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();

    public async Task<int> GetOrCreateAsync(string key, string fingerprint, Func<Task<int>> factory)
    {
        // GetOrAdd puede construir el Entry candidato más de una vez, pero el Lazy no se ejecuta
        // hasta leer .Value, y solo se lee el del Entry que quedó guardado.
        var entry = _entries.GetOrAdd(key, _ => new Entry(fingerprint, new Lazy<Task<int>>(factory)));

        if (entry.Fingerprint != fingerprint)
        {
            throw new IdempotencyConflictException(key);
        }

        try
        {
            return await entry.Result.Value;
        }
        catch
        {
            // Si la creación falló (por ejemplo, payload inválido) no se creó nada: se libera la key.
            // Solo se borra si sigue siendo este mismo Entry.
            _entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
            throw;
        }
    }
}
