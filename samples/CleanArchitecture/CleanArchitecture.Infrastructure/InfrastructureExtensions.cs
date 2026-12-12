using Arcanic.Repository;
using CleanArchitecture.Infrastructure.Persistence;
using CleanArchitecture.Infrastructure.Persistence.Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CleanArchitecture.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        // The application registers its DbContext; Arcanic.Repository adds the IUnitOfWork over it and the repositories.
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

        // The writes go through EF Core (ProductRepository), the reads through Dapper (ProductReadRepository), on the
        // AppDbContext's connection: nothing more to register for Dapper but its Guid format.
        SqliteGuidTypeHandler.Register();

        services
            .AddArcanicRepository<AppDbContext>()
            .AddRepositoriesFromAssemblyContaining<AppDbContext>()
            // A span and a duration metric for every save and built-in read, exported by the host's OpenTelemetry setup (Program.cs).
            .AddTelemetry();

        return services;
    }

    // A sample creates its database on startup; a real application applies migrations instead.
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreatedAsync();
    }
}
