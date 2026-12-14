using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Payments.UnitTests.Fakes;

namespace Payments.IntegrationTests;

public class CreateOrderTests : ApiTestBase
{
    [Fact]
    public async Task Valid_order_returns_201_with_location_and_the_provider_fees()
    {
        Factory.PagaFacil.Fees = [new("Cash Fee", 15.00m)];

        var response = await PostOrderAsync(Body("Cash", 2221m, 1200m));
        var order = await response.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/orders/{order!.OrderId}", response.Headers.Location!.AbsolutePath);
        Assert.Equal("Created", order.Status);
        Assert.Equal("Cash", order.PaymentMode);
        Assert.Equal(3421m, order.Amount);
        Assert.Equal("PagaFacil", order.Provider);
        Assert.Equal([new LineDto("Cash Fee", 15.00m)], order.Fees);
    }

    [Fact]
    public async Task Missing_idempotency_key_is_400()
    {
        var response = await Client.PostAsJsonAsync("/api/orders", Body("Cash", 100m), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, Factory.PagaFacil.CreateCalls);
    }

    [Fact]
    public async Task Too_long_idempotency_key_is_400()
    {
        var response = await PostOrderAsync(Body("Cash", 100m), new string('k', 101));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Same_key_and_body_returns_the_same_order_and_calls_the_provider_once()
    {
        var first = await PostOrderAsync(Body("Cash", 100m), "key-1");
        var second = await PostOrderAsync(Body("Cash", 100m), "key-1");

        var a = await first.Content.ReadFromJsonAsync<OrderDto>(Ct);
        var b = await second.Content.ReadFromJsonAsync<OrderDto>(Ct);
        Assert.Equal(a!.OrderId, b!.OrderId);
        Assert.Equal(1, Factory.PagaFacil.CreateCalls);
    }

    [Fact]
    public async Task Same_key_with_another_body_is_409()
    {
        await PostOrderAsync(Body("Cash", 100m), "key-1");

        var response = await PostOrderAsync(Body("Cash", 200m), "key-1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_requests_with_the_same_key_create_one_order()
    {
        Factory.PagaFacil.CreateDelay = TimeSpan.FromMilliseconds(50);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostOrderAsync(Body("Cash", 100m), "key-1")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var list = await Client.GetFromJsonAsync<List<OrderDto>>("/api/orders", Ct);
        Assert.Single(list!);
        Assert.Equal(1, Factory.PagaFacil.CreateCalls);
    }

    public static TheoryData<string> InvalidBodies => new()
    {
        """{ "products": [{ "name": "A", "unitPrice": 10 }] }""",                       // sin paymentMode
        """{ "paymentMode": "Bitcoin", "products": [{ "name": "A", "unitPrice": 10 }] }""", // método inexistente
        """{ "paymentMode": 1, "products": [{ "name": "A", "unitPrice": 10 }] }""",        // enum como número
        """{ "paymentMode": "Cash", "products": [] }""",                                 // sin productos
        """{ "paymentMode": "Cash" }""",                                                 // products ausente
        """{ "paymentMode": "Cash", "products": [{ "name": "A", "unitPrice": 0 }] }""",   // precio 0
        """{ "paymentMode": "Cash", "products": [{ "name": "", "unitPrice": 10 }] }""",   // sin nombre
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_body_is_400_and_no_provider_is_called(string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, Factory.PagaFacil.CreateCalls + Factory.CazaPagos.CreateCalls);
    }

    [Fact]
    public async Task Errors_are_problem_details()
    {
        await PostOrderAsync(Body("Cash", 100m), "key-1");

        var response = await PostOrderAsync(Body("Cash", 200m), "key-1");

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(409, problem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Provider_timeout_returns_202_Unknown_and_the_detail_reconciles_it()
    {
        Factory.PagaFacil.CreateError = FakePaymentProvider.Unavailable("PagaFacil");
        Factory.PagaFacil.CreateStoresBeforeError = true;

        var response = await PostOrderAsync(Body("Cash", 100m));
        var order = await response.Content.ReadFromJsonAsync<OrderDto>(Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Unknown", order!.Status);

        var detail = await GetOrderAsync(order.OrderId);
        Assert.Equal("Created", detail.Status);
        Assert.Equal("PagaFacil-1", detail.ProviderOrderId);
    }

    [Fact]
    public async Task Provider_rejection_returns_502_with_the_order_id()
    {
        Factory.PagaFacil.CreateError = FakePaymentProvider.Rejected("PagaFacil");

        var response = await PostOrderAsync(Body("Cash", 100m));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var orderId = problem.RootElement.GetProperty("orderId").GetInt32();
        var detail = await GetOrderAsync(orderId);
        Assert.Equal("Failed", detail.Status);
        Assert.Equal("ProviderRejected", detail.FailureReason);
    }

    [Fact]
    public async Task No_provider_reached_returns_503()
    {
        Factory.PagaFacil.CreateError = FakePaymentProvider.NotReached("PagaFacil");
        Factory.CazaPagos.CreateError = FakePaymentProvider.NotReached("CazaPagos");

        var response = await PostOrderAsync(Body("Card", 1000m));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Fallback_to_the_next_provider_returns_201()
    {
        Factory.PagaFacil.CreateError = FakePaymentProvider.NotReached("PagaFacil");

        var order = await CreateOrderAsync("Card", 1000m);

        Assert.Equal("CazaPagos", order.Provider);
        Assert.Equal("Created", order.Status);
    }
}

public class CreateOrderWithOneProviderTests() : ApiTestBase(onlyPagaFacil: true)
{
    [Fact]
    public async Task Method_without_a_provider_is_422()
    {
        var response = await PostOrderAsync(Body("Transfer", 100m));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }
}
