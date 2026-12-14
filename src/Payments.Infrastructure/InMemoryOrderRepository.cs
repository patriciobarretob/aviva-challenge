using System.Collections.Concurrent;
using Payments.Application.Orders;
using Payments.Domain.Orders;

namespace Payments.Infrastructure;

/// <summary>Repositorio en memoria y thread safe. Se registra como singleton.</summary>
public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly ConcurrentDictionary<int, Order> _orders = new();
    private int _lastId;

    public int NextId() => Interlocked.Increment(ref _lastId);

    public void Add(Order order)
    {
        if (!_orders.TryAdd(order.Id, order))
        {
            throw new InvalidOperationException($"Order {order.Id} already exists.");
        }
    }

    public Order? Get(int id) => _orders.GetValueOrDefault(id);

    public IReadOnlyList<Order> List() => _orders.Values.OrderByDescending(o => o.Id).ToList();
}
