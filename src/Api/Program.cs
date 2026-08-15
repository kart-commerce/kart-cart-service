using Kart.Cart.Api;
using Kart.Cart.Api.Endpoints;
using Kart.Cart.Api.Middleware;
using Kart.Cart.Application;
using Kart.Cart.Application.Common.Interfaces;
using Kart.Cart.Infrastructure;
using Kart.Shared.Auditing;
using Kart.Shared.Configuration;
using Kart.Shared.ErrorHandling;
using Kart.Shared.Observability;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// kart-conventions.md Configuration Management: GlobalConfig external-secrets-file bootstrap,
// shared across every service - never reimplemented per service. See appsettings.Local.json.example.
builder.AddKartGlobalConfig("kart-cart-service");

builder.AddKartObservability("kart-cart-service");

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentPrincipalAccessor, HttpContextCurrentPrincipalAccessor>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddKartAuditing();

// No .Map<TException>() calls needed: this service's business/domain errors all flow through
// the Result/Error pattern (kart-conventions.md), returned directly by endpoint handlers as a
// Problem response - never thrown as exceptions. FluentValidation's ValidationException (the
// one exception type this service's pipeline does throw, via ValidationBehaviour) is handled by
// KartErrorHandlingOptions' own default (HandleFluentValidationExceptions = true).
builder.Services.AddKartErrorHandling();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseKartErrorHandling();
app.UseHttpsRedirection();
app.UseSerilogRequestLogging();

app.UseAuthentication();
app.UseMiddleware<CartContextEnrichmentMiddleware>();
app.UseAuthorization();

app.MapPrometheusScrapingEndpoint();

// k8s liveness/readiness probes (kart-infra's shared service-chart default paths) - a bare
// process-alive/DI-container-healthy check, not a deep dependency probe: a slow/unreachable
// Postgres/Mongo/Redis/RabbitMQ should surface as elevated request latency/error rate (scraped
// via /metrics) and trigger circuit breakers, not flap this pod's own liveness status.
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");

app.MapCartEndpoints();

app.Run();

public partial class Program;
