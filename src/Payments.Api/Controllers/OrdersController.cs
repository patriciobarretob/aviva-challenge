using Microsoft.AspNetCore.Mvc;
using Payments.Api.Contracts;
using Payments.Application.Orders;
using Payments.Domain;
using Payments.Domain.Orders;

namespace Payments.Api.Controllers;

/// <summary>
/// Endpoints de órdenes. Los errores de negocio y de proveedor los traduce DomainExceptionHandler;
/// aquí solo se decide el código de éxito según el estado de la orden.
/// </summary>
[ApiController]
[Route("api/orders")]
public sealed class OrdersController(OrdersService orders) : ControllerBase
{
    // Límite para que nadie llene la memoria del store de idempotencia con keys enormes.
    private const int MaxIdempotencyKeyLength = 100;

    /// <summary>
    /// 201 si el proveedor la creó, 202 si el resultado es desconocido (se reconcilia al leer el detalle),
    /// 502 si el proveedor la rechazó, 503 si no se alcanzó a ningún proveedor. Un reintento con la
    /// misma Idempotency-Key devuelve la misma orden con el código que corresponde a su estado actual.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CreateOrderRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > MaxIdempotencyKeyLength)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Missing or invalid Idempotency-Key header",
                detail: $"Send a unique Idempotency-Key header (1 to {MaxIdempotencyKeyLength} characters) per order.");
        }

        var order = await orders.CreateAsync(idempotencyKey, ToCommand(request), ct);
        var body = OrderResponse.From(order);

        return order.Status switch
        {
            OrderStatus.Failed when order.FailureReason == OrderFailureReason.ProviderRejected =>
                FailedOrder(StatusCodes.Status502BadGateway, "The payment provider rejected the order", order),
            OrderStatus.Failed =>
                FailedOrder(StatusCodes.Status503ServiceUnavailable, "No payment provider could take the order", order),
            OrderStatus.Creating or OrderStatus.Unknown =>
                AcceptedAtAction(nameof(Get), new { id = order.Id }, body),
            _ => CreatedAtAction(nameof(Get), new { id = order.Id }, body),
        };
    }

    /// <summary>
    /// Vista previa para la UI: qué proveedor elegiría el create y con qué comisión, según las reglas
    /// locales. No crea nada, no llama a proveedores y no necesita Idempotency-Key.
    /// </summary>
    [HttpPost("quote")]
    public QuoteResponse Quote(CreateOrderRequest request) => QuoteResponse.From(orders.Quote(ToCommand(request)));

    // Los null se pasan tal cual: el dominio los rechaza con InvalidOrderException (400).
    private static CreateOrderCommand ToCommand(CreateOrderRequest request) => new(
        request.PaymentMode!.Value,
        request.Products!.Select(p => p is null ? null! : new Product(p.Name ?? string.Empty, p.UnitPrice)).ToList());

    /// <summary>Lista local: no consulta a los proveedores, así funciona aunque estén caídos.</summary>
    [HttpGet]
    public IEnumerable<OrderResponse> List() => orders.List().Select(o => OrderResponse.From(o));

    /// <summary>Detalle: refresca el estado con el proveedor o reconcilia; stale=true si no respondió.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderResponse>> Get(int id, CancellationToken ct)
    {
        var view = await orders.GetAsync(id, ct);
        return view is null ? NotFound() : OrderResponse.From(view.Order, view.Stale);
    }

    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<OrderResponse>> Pay(int id, CancellationToken ct)
    {
        var order = await orders.PayAsync(id, ct);
        return order is null ? NotFound() : OrderResponse.From(order);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderResponse>> Cancel(int id, CancellationToken ct)
    {
        var order = await orders.CancelAsync(id, ct);
        return order is null ? NotFound() : OrderResponse.From(order);
    }

    private ObjectResult FailedOrder(int status, string title, Order order)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title,
            detail: $"Order {order.Id} failed: {order.FailureReason}.");
        problem.Extensions["orderId"] = order.Id;
        problem.Extensions["failureReason"] = order.FailureReason?.ToString();

        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
