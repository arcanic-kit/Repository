using System.Reflection;
using Arcanic.Mediator;
using Arcanic.Mediator.Abstractions.Configuration;
using Arcanic.Mediator.Command;
using Arcanic.Mediator.Query;
using Microsoft.Extensions.DependencyInjection;

namespace CleanArchitecture.Application;

public static class ApplicationExtensions
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Handlers are scoped: they use the repositories and the unit of work of the request's scope.
        services.AddArcanicMediator(configuration =>
            {
                configuration.MediatorLifetime = InstanceLifetime.Scoped;
                configuration.HandlerLifetime = InstanceLifetime.Scoped;
            })
            .AddCommands(Assembly.GetExecutingAssembly())
            .AddQueries(Assembly.GetExecutingAssembly())
            // A span and a duration metric for every command and query, exported by the host's OpenTelemetry setup (Program.cs).
            .AddTelemetry();

        return services;
    }
}
