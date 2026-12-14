using System.Text.Json.Serialization;
using Payments.Api;
using Payments.Api.ErrorHandling;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Enums como texto ("Cash", "Created"). Sin enteros: un "paymentMode": 7 debe ser 400, no un valor inventado.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddHealthChecks();
builder.Services.AddPaymentsCore();
builder.Services.AddPaymentProviders(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Expone Program a WebApplicationFactory en los tests de integración.
public partial class Program;
