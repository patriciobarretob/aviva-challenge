using Payments.Application.Idempotency;
using Payments.Infrastructure;

namespace Payments.UnitTests.Infrastructure;

public class InMemoryIdempotencyStoreTests
{
    private readonly InMemoryIdempotencyStore _store = new();

    [Fact]
    public async Task Same_key_and_fingerprint_runs_the_factory_once_and_returns_its_result()
    {
        var calls = 0;
        Task<int> Factory() => Task.FromResult(Interlocked.Increment(ref calls) + 41);

        var first = await _store.GetOrCreateAsync("k", "fp", Factory);
        var second = await _store.GetOrCreateAsync("k", "fp", Factory);

        Assert.Equal(42, first);
        Assert.Equal(42, second);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Same_key_with_another_fingerprint_is_a_conflict()
    {
        await _store.GetOrCreateAsync("k", "fp-1", () => Task.FromResult(1));

        var ex = await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            _store.GetOrCreateAsync("k", "fp-2", () => Task.FromResult(2)));
        Assert.Equal("k", ex.Key);
    }

    [Fact]
    public async Task Different_keys_are_independent()
    {
        Assert.Equal(1, await _store.GetOrCreateAsync("a", "fp", () => Task.FromResult(1)));
        Assert.Equal(2, await _store.GetOrCreateAsync("b", "fp", () => Task.FromResult(2)));
    }

    [Fact]
    public async Task Concurrent_calls_with_the_same_key_run_the_factory_once()
    {
        var calls = 0;
        var release = new TaskCompletionSource();
        async Task<int> SlowFactory()
        {
            Interlocked.Increment(ref calls);
            await release.Task;
            return 7;
        }

        var pending = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => _store.GetOrCreateAsync("k", "fp", SlowFactory)))
            .ToArray();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        release.SetResult();
        var results = await Task.WhenAll(pending);

        Assert.All(results, r => Assert.Equal(7, r));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task A_failed_factory_frees_the_key()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _store.GetOrCreateAsync("k", "fp-1", () => Task.FromException<int>(new InvalidOperationException())));

        // La key quedó libre: se puede usar de nuevo, incluso con otro payload.
        Assert.Equal(5, await _store.GetOrCreateAsync("k", "fp-2", () => Task.FromResult(5)));
    }
}
