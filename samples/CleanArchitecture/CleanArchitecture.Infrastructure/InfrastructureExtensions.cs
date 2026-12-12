using Arcanic.Repository;
using CleanArchitecture.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CleanArchitecture.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        // The application registers its DbContext; Arcanic.Repository adds the IUnitOfWork over it and the repositories.
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

        services
            .AddArcanicRepository<AppDbContext>()
            .AddRepositoriesFromAssemblyContaining<AppDbContext>();

        return services;
    }

    // A sample creates its database on startup; a real application applies migrations instead.
    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreatedAsync();
    }
}
