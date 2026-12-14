using Payments.Domain.Orders;

namespace Payments.Application.Orders;

public interface IOrderRepository
{
    /// <summary>Siguiente id secuencial. Seguro para llamadas concurrentes.</summary>
    int NextId();

    void Add(Order order);

    Order? Get(int id);

    /// <summary>Todas las órdenes, la más nueva primero.</summary>
    IReadOnlyList<Order> List();
}
