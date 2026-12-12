var builder = DistributedApplication.CreateBuilder(args);

// The Web API exports its OpenTelemetry data (ASP.NET Core, Arcanic.Mediator, Arcanic.Repository and EF Core) over OTLP;
// Aspire points it at the dashboard through the OTEL_* environment variables, so traces and metrics appear there with
// no extra setup.
// OTEL_SEMCONV_STABILITY_OPT_IN=database switches EF Core's instrumentation to the current database conventions: its SQL
// spans are named after the statement (INSERT, UPDATE, DELETE, SELECT) instead of "main", and carry the SQL in
// db.query.text, like the Dapper repositories' spans. The instrumentation reads it from the environment only; the Web
// API's launch profile sets it too, for a run without the AppHost.
builder.AddDotnetProject("webapi", "../CleanArchitecture.WebApi/CleanArchitecture.WebApi.csproj")
    .WithEnvironment("OTEL_SEMCONV_STABILITY_OPT_IN", "database");

builder.Build().Run();
