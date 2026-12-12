using Arcanic.Mediator.Request.Abstractions;
using CleanArchitecture.Application;
using CleanArchitecture.Application.Products;
using CleanArchitecture.Infrastructure;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Products")
    ?? throw new InvalidOperationException("Set the 'Products' connection string."));

// App-wide OpenTelemetry setup. The mediator's and the repositories' spans and metrics join it through their
// AddTelemetry() calls. EF Core's instrumentation adds the SQL commands of the writes, so a request traces as
// POST /products > Send CreateProductCommand > Handle CreateProductCommandHandler > SaveChanges AppDbContext > INSERT
// (named after the statement with OTEL_SEMCONV_STABILITY_OPT_IN=database, which the launch profile and the AppHost set;
// "main" without it); the repositories' AddTelemetry() adds those of the Dapper reads:
// GET /products > ... > List ProductReadRepository > SELECT Product.
// Exported over OTLP: run CleanArchitecture.AppHost and Aspire sets the OTEL_* environment variables (endpoint,
// service name), so everything shows up in the Aspire dashboard. Run on its own, the API sends to the OTLP default
// (localhost:4317), and the export fails quietly when nothing listens there.
builder.Services.AddOpenTelemetry()
    .WithTracing(static tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddEntityFrameworkCoreInstrumentation())
    .WithMetrics(static metrics => metrics.AddAspNetCoreInstrumentation())
    .UseOtlpExporter();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

var products = app.MapGroup("/products").WithTags("Products");

products.MapGet("/", (IMediator mediator, CancellationToken cancellationToken) =>
    mediator.SendAsync(new ListProductsQuery(), cancellationToken));

products.MapGet("/{id:guid}", async Task<IResult> (Guid id, IMediator mediator, CancellationToken cancellationToken) =>
    await mediator.SendAsync(new GetProductByIdQuery(id), cancellationToken) is { } product
        ? TypedResults.Ok(product)
        : TypedResults.NotFound());

products.MapPost("/", async Task<IResult> (CreateProductRequest request, IMediator mediator, CancellationToken cancellationToken) =>
    await mediator.SendAsync(new CreateProductCommand(request.Name, request.Price), cancellationToken) is { } id
        ? TypedResults.Created($"/products/{id}", new { id })
        : TypedResults.Conflict(new { error = $"A product named '{request.Name}' already exists." }));

products.MapPut("/{id:guid}/price", async Task<IResult> (Guid id, ChangePriceRequest request, IMediator mediator, CancellationToken cancellationToken) =>
    await mediator.SendAsync(new ChangeProductPriceCommand(id, request.Price), cancellationToken)
        ? TypedResults.NoContent()
        : TypedResults.NotFound());

products.MapPost("/{id:guid}/reviews", async Task<IResult> (Guid id, AddReviewRequest request, IMediator mediator, CancellationToken cancellationToken) =>
    await mediator.SendAsync(new AddProductReviewCommand(id, request.Rating, request.Comment), cancellationToken) is { } reviewId
        ? TypedResults.Created($"/products/{id}", new { id = reviewId })
        : TypedResults.NotFound());

products.MapDelete("/{id:guid}", async Task<IResult> (Guid id, IMediator mediator, CancellationToken cancellationToken) =>
    await mediator.SendAsync(new DeleteProductCommand(id), cancellationToken)
        ? TypedResults.NoContent()
        : TypedResults.NotFound());

app.Run();

internal sealed record CreateProductRequest(string Name, decimal Price);

internal sealed record ChangePriceRequest(decimal Price);

internal sealed record AddReviewRequest(int Rating, string Comment);
