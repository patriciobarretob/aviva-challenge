using System.Collections.Concurrent;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.UnitTests.Fakes;

/// <summary>
/// Proveedor en memoria configurable para tests: guarda sus órdenes, cuenta las llamadas
/// y puede simular rechazos, caídas o "lo creó pero no respondió".
/// </summary>
public sealed class FakePaymentProvider(string name) : IPaymentProvider
{
    private readonly ConcurrentDictionary<string, ProviderOrder> _orders = new();
    private int _nextId;

    public string Name => name;

    /// <summary>Si no es null, CreateAsync la lanza.</summary>
    public Exception? CreateError { get; set; }

    /// <summary>Con CreateError: guarda la orden antes de lanzar (el proveedor la creó pero la respuesta se perdió).</summary>
    public bool CreateStoresBeforeError { get; set; }

    /// <summary>Si no es null, Get, List, Pay y Cancel la lanzan (proveedor caído).</summary>
    public Exception? Error { get; set; }

    /// <summary>Comisiones que devuelve el create.</summary>
    public IReadOnlyList<OrderFee> Fees { get; set; } = [];

    /// <summary>Impuestos que devuelve el create.</summary>
    public IReadOnlyList<OrderTax> Taxes { get; set; } = [];

    /// <summary>Demora del create, para forzar llamadas que se pisan.</summary>
    public TimeSpan CreateDelay { get; set; } = TimeSpan.Zero;

    /// <summary>Se completa cuando un create exitoso ya guardó la orden, antes de responder.</summary>
    public TaskCompletionSource CreateStored { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Si no es null, el create espera esta tarea después de guardar la orden y antes de responder:
    /// simula un proveedor que ya creó la orden pero cuya respuesta todavía no llega.
    /// </summary>
    public Task? HoldCreateResponse { get; set; }

    public int CreateCalls;
    public int GetCalls;
    public int ListCalls;
    public int PayCalls;
    public int CancelCalls;

    public static ProviderRejectedException Rejected(string provider) => new(provider, 400, "bad request");

    /// <summary>Sin respuesta clara después de enviar la request (timeout, 5xx): pudo haberla creado.</summary>
    public static ProviderUnavailableException Unavailable(string provider) => new(provider, "timeout");

    /// <summary>La request nunca salió (circuito abierto, conexión rechazada): seguro no la creó.</summary>
    public static ProviderUnavailableException NotReached(string provider) =>
        new(provider, "circuit open", requestSent: false);

    /// <summary>Agrega una orden que ya existe del lado del proveedor.</summary>
    public ProviderOrder Seed(PaymentMethod method, IReadOnlyList<Product> products,
        ProviderOrderStatus status = ProviderOrderStatus.Pending)
    {
        var order = new ProviderOrder(NewId(), method, status, products, Fees, Taxes);
        _orders[order.Id] = order;
        return order;
    }

    public void SetStatus(string id, ProviderOrderStatus status) => _orders[id] = _orders[id] with { Status = status };

    public ProviderOrderStatus StatusOf(string id) => _orders[id].Status;

    public int OrderCount => _orders.Count;

    public async Task<ProviderOrder> CreateAsync(PaymentMethod method, IReadOnlyList<Product> products, CancellationToken ct)
    {
        Interlocked.Increment(ref CreateCalls);
        if (CreateDelay > TimeSpan.Zero)
        {
            await Task.Delay(CreateDelay, ct);
        }

        if (CreateError is not null)
        {
            if (CreateStoresBeforeError)
            {
                Seed(method, products);
            }

            throw CreateError;
        }

        var created = Seed(method, products);
        CreateStored.TrySetResult();
        if (HoldCreateResponse is not null)
        {
            await HoldCreateResponse;
        }

        return created;
    }

    public Task<ProviderOrder?> GetAsync(string providerOrderId, CancellationToken ct)
    {
        Interlocked.Increment(ref GetCalls);
        ThrowIfDown();
        return Task.FromResult(_orders.GetValueOrDefault(providerOrderId));
    }

    public Task<IReadOnlyList<ProviderOrder>> ListAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref ListCalls);
        ThrowIfDown();
        return Task.FromResult<IReadOnlyList<ProviderOrder>>(_orders.Values.ToList());
    }

    public Task PayAsync(string providerOrderId, CancellationToken ct)
    {
        Interlocked.Increment(ref PayCalls);
        ThrowIfDown();
        SetStatus(providerOrderId, ProviderOrderStatus.Paid);
        return Task.CompletedTask;
    }

    public Task CancelAsync(string providerOrderId, CancellationToken ct)
    {
        Interlocked.Increment(ref CancelCalls);
        ThrowIfDown();
        SetStatus(providerOrderId, ProviderOrderStatus.Cancelled);
        return Task.CompletedTask;
    }

    private void ThrowIfDown()
    {
        if (Error is not null)
        {
            throw Error;
        }
    }

    private string NewId() => $"{name}-{Interlocked.Increment(ref _nextId)}";
}
