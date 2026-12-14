using Microsoft.Extensions.Logging;
using Payments.Application.Concurrency;
using Payments.Application.Idempotency;
using Payments.Application.Providers;
using Payments.Domain.Fees;
using Payments.Domain.Orders;

namespace Payments.Application.Orders;

/// <summary>
/// Casos de uso de órdenes. Regla general: lo local se guarda primero y el estado local solo
/// avanza cuando el proveedor confirma. Todas las operaciones sobre una orden toman su lock,
/// así una lectura nunca reconcilia una orden cuyo create sigue en vuelo.
/// Se registra como singleton.
/// </summary>
public sealed class OrdersService(
    IOrderRepository repository,
    IIdempotencyStore idempotency,
    ProviderSelector selector,
    ProviderRegistry providers,
    KeyedLock locks,
    TimeProvider time,
    ILogger<OrdersService> logger)
{
    // Serializa las reconciliaciones para que dos órdenes Unknown con el mismo payload no se
    // vinculen a la misma orden del proveedor al mismo tiempo. Contra un create en vuelo no
    // protege (el create no toma este lock): eso lo cubre MatchKind.Deferred.
    private readonly SemaphoreSlim _reconcileLock = new(1, 1);

    public async Task<Order> CreateAsync(string idempotencyKey, CreateOrderCommand command, CancellationToken ct)
    {
        // La creación compartida no usa el token de esta request: si el primer cliente se
        // desconecta, las demás requests con la misma key siguen esperando el mismo resultado.
        var orderId = await idempotency.GetOrCreateAsync(idempotencyKey, command.Fingerprint(), () => CreateNewAsync(command));
        return repository.Get(orderId)!;
    }

    public IReadOnlyList<Order> List() => repository.List();

    /// <summary>
    /// Cotiza sin crear nada ni llamar a proveedores: las mismas validaciones y el mismo ranking que
    /// usa el create con las reglas locales. Es una estimación: el create puede terminar en otro
    /// proveedor (fallback) y la orden guarda las comisiones que el proveedor cobre de verdad.
    /// </summary>
    public OrderQuote Quote(CreateOrderCommand command)
    {
        var amount = Order.CalculateAmount(command.Products);
        return new OrderQuote(amount, selector.RankByFee(amount, command.Method));
    }

    public async Task<OrderView?> GetAsync(int id, CancellationToken ct)
    {
        var order = repository.Get(id);
        if (order is null)
        {
            return null;
        }

        using (await locks.AcquireAsync(id, ct))
        {
            var provider = providers.Get(order.ProviderName);
            try
            {
                switch (order.Status)
                {
                    case OrderStatus.Creating or OrderStatus.Unknown:
                        await ReconcileAsync(order, provider, ct);
                        break;
                    case OrderStatus.Failed:
                        // No existe del lado del proveedor: no hay nada que consultar.
                        break;
                    default:
                        await RefreshAsync(order, provider, ct);
                        break;
                }

                return new OrderView(order, Stale: false);
            }
            catch (ProviderUnavailableException ex)
            {
                logger.LogWarning(ex, "Order {OrderId}: {Provider} unavailable, returning local data", order.Id, order.ProviderName);
                return new OrderView(order, Stale: true);
            }
        }
    }

    public async Task<Order?> PayAsync(int id, CancellationToken ct)
    {
        var order = repository.Get(id);
        if (order is null)
        {
            return null;
        }

        using (await locks.AcquireAsync(id, ct))
        {
            // Valida antes de llamar al proveedor: pagar una orden cancelada es 409 sin tocarlo.
            order.EnsureCanPay();
            if (order.Status == OrderStatus.Paid)
            {
                return order;
            }

            await providers.Get(order.ProviderName).PayAsync(order.ProviderOrderId!, ct);
            order.Pay();
            return order;
        }
    }

    public async Task<Order?> CancelAsync(int id, CancellationToken ct)
    {
        var order = repository.Get(id);
        if (order is null)
        {
            return null;
        }

        using (await locks.AcquireAsync(id, ct))
        {
            // Valida antes de llamar al proveedor: cancelar una orden pagada es 409 sin tocarlo.
            order.EnsureCanCancel();
            if (order.Status == OrderStatus.Cancelled)
            {
                return order;
            }

            await providers.Get(order.ProviderName).CancelAsync(order.ProviderOrderId!, ct);
            order.Cancel();
            return order;
        }
    }

    private async Task<int> CreateNewAsync(CreateOrderCommand command)
    {
        // Si algo de esto lanza, no se guardó nada y la Idempotency-Key se libera.
        var amount = Order.CalculateAmount(command.Products);
        var ranking = selector.RankByFee(amount, command.Method);
        var order = Order.Create(repository.NextId(), command.Method, command.Products, ranking[0].ProviderName, time.GetUtcNow());

        // El lock se toma antes de guardar, así nadie puede leer la orden en Creating sin esperar.
        using (await locks.AcquireAsync(order.Id, CancellationToken.None))
        {
            repository.Add(order);

            // Del más barato al más caro. Solo se pasa al siguiente si la request nunca llegó al anterior.
            foreach (var quote in ranking)
            {
                if (quote.ProviderName != order.ProviderName)
                {
                    logger.LogWarning("Order {OrderId}: {Previous} was not reached, falling back to {Next}",
                        order.Id, order.ProviderName, quote.ProviderName);
                    order.ReassignProvider(quote.ProviderName);
                }

                if (await TryCreateAtAsync(order, quote))
                {
                    return order.Id;
                }
            }

            logger.LogWarning("Order {OrderId}: no provider could be reached, marked as failed", order.Id);
            order.MarkFailed(OrderFailureReason.NoProviderReached);
        }

        return order.Id;
    }

    /// <summary>
    /// Intenta crear la orden en el proveedor de la cotización. Devuelve false solo si la request
    /// nunca llegó al proveedor, que es el único caso en que es seguro probar con otro.
    /// </summary>
    private async Task<bool> TryCreateAtAsync(Order order, ProviderQuote quote)
    {
        try
        {
            var created = await providers.Get(quote.ProviderName).CreateAsync(order.Method, order.Products, CancellationToken.None);
            order.MarkCreated(created.Id, created.Fees, created.Taxes);
            WarnIfFeesDiffer(order, quote);
            return true;
        }
        catch (ProviderRejectedException ex)
        {
            logger.LogWarning(ex, "Order {OrderId}: {Provider} rejected the create", order.Id, order.ProviderName);
            order.MarkFailed(OrderFailureReason.ProviderRejected);
            return true;
        }
        catch (ProviderUnavailableException ex) when (!ex.RequestSent)
        {
            logger.LogWarning(ex, "Order {OrderId}: request to {Provider} was never sent", order.Id, order.ProviderName);
            return false;
        }
        catch (Exception ex)
        {
            // Timeout, red, 5xx, o una respuesta que no pudimos leer: el proveedor pudo haberla
            // creado. Queda Unknown y se reconcilia al leer el detalle. No se reintenta el POST
            // ni se prueba con otro proveedor, porque podría duplicarla.
            logger.LogWarning(ex, "Order {OrderId}: create at {Provider} has an unknown outcome", order.Id, order.ProviderName);
            order.MarkUnknown();
            return true;
        }
    }

    private async Task RefreshAsync(Order order, IPaymentProvider provider, CancellationToken ct)
    {
        var remote = await provider.GetAsync(order.ProviderOrderId!, ct);
        if (remote is null)
        {
            logger.LogWarning("Order {OrderId}: {Provider} does not know order {ProviderOrderId}",
                order.Id, order.ProviderName, order.ProviderOrderId);
            return;
        }

        ApplyProviderStatus(order, remote.Status);
    }

    private async Task ReconcileAsync(Order order, IPaymentProvider provider, CancellationToken ct)
    {
        await _reconcileLock.WaitAsync(ct);
        try
        {
            var candidates = await provider.ListAsync(ct);

            // El estado local se lee después del listado, a propósito: si una orden del proveedor
            // aparece en el listado, su orden local ya estaba guardada (se guarda antes de llamar al
            // proveedor), así que aquí figura como vinculada o como create en vuelo (Creating).
            var others = repository.List()
                .Where(o => o.ProviderName == order.ProviderName && o.Id != order.Id)
                .ToList();
            var linkedIds = others
                .Where(o => o.ProviderOrderId is not null)
                .Select(o => o.ProviderOrderId!)
                .ToHashSet();
            var inFlight = others.Where(o => o.Status == OrderStatus.Creating);

            var result = ReconciliationMatcher.Match(order, candidates, linkedIds, inFlight);
            switch (result.Kind)
            {
                case MatchKind.One:
                    order.MarkCreated(result.Match!.Id, result.Match.Fees, result.Match.Taxes);
                    ApplyProviderStatus(order, result.Match.Status);
                    logger.LogInformation("Order {OrderId}: reconciled with {Provider} order {ProviderOrderId}",
                        order.Id, order.ProviderName, result.Match.Id);
                    break;
                case MatchKind.None:
                    order.MarkFailed(OrderFailureReason.NotFoundAtProvider);
                    logger.LogInformation("Order {OrderId}: not found at {Provider}, marked as failed", order.Id, order.ProviderName);
                    break;
                case MatchKind.Many:
                    logger.LogWarning("Order {OrderId}: several orders at {Provider} match, it stays unknown",
                        order.Id, order.ProviderName);
                    break;
                case MatchKind.Deferred:
                    logger.LogInformation("Order {OrderId}: a create with the same payload is in flight at {Provider}, reconciliation deferred",
                        order.Id, order.ProviderName);
                    break;
            }
        }
        finally
        {
            _reconcileLock.Release();
        }
    }

    /// <summary>
    /// Aplica el estado del proveedor solo si la orden local está en Created. Si se contradicen
    /// (por ejemplo, local Paid y proveedor Cancelled) se queda lo local y se registra un warning.
    /// </summary>
    private void ApplyProviderStatus(Order order, ProviderOrderStatus remote)
    {
        var expected = remote switch
        {
            ProviderOrderStatus.Paid => OrderStatus.Paid,
            ProviderOrderStatus.Cancelled => OrderStatus.Cancelled,
            _ => OrderStatus.Created,
        };

        if (order.Status == expected)
        {
            return;
        }

        if (order.Status == OrderStatus.Created && expected == OrderStatus.Paid)
        {
            order.Pay();
        }
        else if (order.Status == OrderStatus.Created && expected == OrderStatus.Cancelled)
        {
            order.Cancel();
        }
        else
        {
            logger.LogWarning("Order {OrderId}: status conflict, local {LocalStatus} but {Provider} says {RemoteStatus}; keeping local",
                order.Id, order.Status, order.ProviderName, remote);
        }
    }

    private void WarnIfFeesDiffer(Order order, ProviderQuote quote)
    {
        var providerTotal = order.Fees.Sum(f => f.Amount);
        if (providerTotal != quote.Fee)
        {
            logger.LogWarning("Order {OrderId}: {Provider} charged fees {ProviderFees} but the local rules expected {LocalFee}",
                order.Id, order.ProviderName, providerTotal, quote.Fee);
        }
    }
}
