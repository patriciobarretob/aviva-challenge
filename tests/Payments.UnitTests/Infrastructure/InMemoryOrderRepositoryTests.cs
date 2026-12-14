using Payments.Domain;
using Payments.Domain.Orders;
using Payments.Infrastructure;

namespace Payments.UnitTests.Infrastructure;

public class InMemoryOrderRepositoryTests
{
    private readonly InMemoryOrderRepository _repo = new();

    private Order NewOrder() =>
        Order.Create(_repo.NextId(), PaymentMethod.Cash, [new("Item", 10m)], "PagaFacil", DateTimeOffset.UnixEpoch);

    [Fact]
    public void Ids_are_sequential_starting_at_1()
    {
        Assert.Equal(1, _repo.NextId());
        Assert.Equal(2, _repo.NextId());
    }

    [Fact]
    public async Task Concurrent_NextId_calls_never_repeat_an_id()
    {
        var ids = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(_repo.NextId)));

        Assert.Equal(100, ids.Distinct().Count());
    }

    [Fact]
    public void Add_then_Get_returns_the_same_order()
    {
        var order = NewOrder();
        _repo.Add(order);

        Assert.Same(order, _repo.Get(order.Id));
        Assert.Null(_repo.Get(999));
    }

    [Fact]
    public void Adding_the_same_id_twice_throws()
    {
        var order = NewOrder();
        _repo.Add(order);

        Assert.Throws<InvalidOperationException>(() => _repo.Add(order));
    }

    [Fact]
    public void List_returns_newest_first()
    {
        var first = NewOrder();
        var second = NewOrder();
        _repo.Add(first);
        _repo.Add(second);

        Assert.Equal([second.Id, first.Id], _repo.List().Select(o => o.Id));
    }
}
