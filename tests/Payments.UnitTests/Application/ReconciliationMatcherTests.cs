using Payments.Application.Orders;
using Payments.Application.Providers;
using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.UnitTests.Application;

public class ReconciliationMatcherTests
{
    private static readonly Product Lenovo = new("Laptop Lenovo", 2221m);
    private static readonly Product Dell = new("Laptop Dell", 1200m);

    private static readonly Order Local =
        Order.Create(1, PaymentMethod.Cash, [Lenovo, Dell], "PagaFacil", DateTimeOffset.UnixEpoch);

    private static ProviderOrder Remote(string id, PaymentMethod method, params Product[] products) =>
        new(id, method, ProviderOrderStatus.Pending, products, [], []);

    [Fact]
    public void One_candidate_with_the_same_method_and_products_is_a_match()
    {
        var remote = Remote("p-1", PaymentMethod.Cash, Lenovo, Dell);

        var result = ReconciliationMatcher.Match(Local, [remote, Remote("p-2", PaymentMethod.Cash, Dell)], new HashSet<string>(), []);

        Assert.Equal(MatchKind.One, result.Kind);
        Assert.Same(remote, result.Match);
    }

    [Fact]
    public void No_candidates_is_no_match()
    {
        var result = ReconciliationMatcher.Match(Local, [], new HashSet<string>(), []);

        Assert.Equal(MatchKind.None, result.Kind);
        Assert.Null(result.Match);
    }

    [Fact]
    public void Several_candidates_is_ambiguous()
    {
        var result = ReconciliationMatcher.Match(Local,
            [Remote("p-1", PaymentMethod.Cash, Lenovo, Dell), Remote("p-2", PaymentMethod.Cash, Lenovo, Dell)],
            new HashSet<string>(), []);

        Assert.Equal(MatchKind.Many, result.Kind);
        Assert.Null(result.Match);
    }

    [Fact]
    public void Candidates_already_linked_to_another_order_are_skipped()
    {
        var result = ReconciliationMatcher.Match(Local,
            [Remote("p-1", PaymentMethod.Cash, Lenovo, Dell), Remote("p-2", PaymentMethod.Cash, Lenovo, Dell)],
            new HashSet<string> { "p-1" }, []);

        Assert.Equal(MatchKind.One, result.Kind);
        Assert.Equal("p-2", result.Match!.Id);
    }

    [Fact]
    public void A_different_method_is_not_a_match()
    {
        var result = ReconciliationMatcher.Match(Local, [Remote("p-1", PaymentMethod.Card, Lenovo, Dell)], new HashSet<string>(), []);

        Assert.Equal(MatchKind.None, result.Kind);
    }

    [Fact]
    public void Different_products_are_not_a_match()
    {
        var result = ReconciliationMatcher.Match(Local,
            [Remote("p-1", PaymentMethod.Cash, Lenovo), Remote("p-2", PaymentMethod.Cash, Lenovo, new("Laptop Dell", 1199m))],
            new HashSet<string>(), []);

        Assert.Equal(MatchKind.None, result.Kind);
    }

    // Órdenes locales cuyo create sigue en vuelo: su orden del proveedor puede estar ya en el
    // listado sin que la orden local tenga todavía su ProviderOrderId.
    private static readonly Order InFlightSamePayload =
        Order.Create(2, PaymentMethod.Cash, [Dell, Lenovo], "PagaFacil", DateTimeOffset.UnixEpoch);

    private static readonly Order InFlightOtherPayload =
        Order.Create(3, PaymentMethod.Cash, [Dell], "PagaFacil", DateTimeOffset.UnixEpoch);

    [Fact]
    public void A_match_is_deferred_while_a_create_with_the_same_payload_is_in_flight()
    {
        var result = ReconciliationMatcher.Match(Local, [Remote("p-1", PaymentMethod.Cash, Lenovo, Dell)],
            new HashSet<string>(), [InFlightSamePayload]);

        Assert.Equal(MatchKind.Deferred, result.Kind);
        Assert.Null(result.Match);
    }

    [Fact]
    public void An_in_flight_create_with_another_payload_does_not_block_the_match()
    {
        var result = ReconciliationMatcher.Match(Local, [Remote("p-1", PaymentMethod.Cash, Lenovo, Dell)],
            new HashSet<string>(), [InFlightOtherPayload]);

        Assert.Equal(MatchKind.One, result.Kind);
    }

    [Fact]
    public void No_match_is_still_none_even_with_a_create_in_flight()
    {
        var result = ReconciliationMatcher.Match(Local, [], new HashSet<string>(), [InFlightSamePayload]);

        Assert.Equal(MatchKind.None, result.Kind);
    }

    [Fact]
    public void Product_order_does_not_matter()
    {
        var result = ReconciliationMatcher.Match(Local, [Remote("p-1", PaymentMethod.Cash, Dell, Lenovo)], new HashSet<string>(), []);

        Assert.Equal(MatchKind.One, result.Kind);
    }
}
