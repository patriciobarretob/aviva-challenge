using System.Collections.Concurrent;

namespace Payments.Application.Concurrency;

/// <summary>
/// Un lock asíncrono por id de orden, para que dos operaciones sobre la misma orden
/// (por ejemplo pay y cancel al mismo tiempo) no se pisen mientras esperan al proveedor.
/// Los semáforos no se liberan nunca; con almacenamiento en memoria las órdenes tampoco.
/// Se registra como singleton.
/// </summary>
public sealed class KeyedLock
{
    private readonly ConcurrentDictionary<int, SemaphoreSlim> _locks = new();

    public async Task<IDisposable> AcquireAsync(int key, CancellationToken ct)
    {
        var semaphore = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(ct);
        return new Releaser(semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            // Protege contra un doble Dispose, que liberaría el semáforo dos veces.
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                semaphore.Release();
            }
        }
    }
}
