using Payments.Application.Orders;

namespace Payments.Api.Contracts;

public sealed record QuoteLine(string Provider, decimal Fee);

/// <summary>Provider y Fee son los del más barato (el que elegiría el create); Ranking trae todos.</summary>
public sealed record QuoteResponse(decimal Amount, string Provider, decimal Fee, IReadOnlyList<QuoteLine> Ranking)
{
    public static QuoteResponse From(OrderQuote quote) => new(
        quote.Amount,
        quote.Ranking[0].ProviderName,
        quote.Ranking[0].Fee,
        quote.Ranking.Select(q => new QuoteLine(q.ProviderName, q.Fee)).ToList());
}
