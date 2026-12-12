var builder = DistributedApplication.CreateBuilder(args);

// The Web API exports its OpenTelemetry data (ASP.NET Core, Arcanic.Mediator, Arcanic.Repository and EF Core) over OTLP;
// Aspire points it at the dashboard through the OTEL_* environment variables, so traces and metrics appear there with
// no extra setup.
builder.AddDotnetProject("webapi", "../CleanArchitecture.WebApi/CleanArchitecture.WebApi.csproj");

builder.Build().Run();
