using Arcanic.Repository.Configuration;
using Arcanic.Repository.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Arcanic.Repository;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register Arcanic repositories on Entity Framework Core.
/// </summary>
public static class ArcanicRepositoryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> of <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with the default configuration (scoped repositories, internal classes included).
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>A builder to register repositories, for example with <c>AddRepositoriesFromAssembly</c>.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext =>
        services.AddArcanicRepository<TDbContext>(new ArcanicRepositoryConfiguration());

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> of <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with a custom configuration.
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configures the registration.</param>
    /// <returns>A builder to register repositories.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services, Action<ArcanicRepositoryConfiguration> configuration)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var serviceConfig = new ArcanicRepositoryConfiguration();
        configuration.Invoke(serviceConfig);

        return services.AddArcanicRepository<TDbContext>(serviceConfig);
    }

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> of <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with the specified configuration instance.
    /// </summary>
    /// <remarks>
    /// The context itself is registered by the application, for example with <c>AddDbContext</c>. One unit of work is
    /// registered per application: calling this again, even with another context, keeps the first one.
    /// </remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The registration configuration.</param>
    /// <returns>A builder to register repositories.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services, ArcanicRepositoryConfiguration configuration)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = new DefaultArcanicRepositoryBuilder(services, configuration);

        services.TryAddScoped<IUnitOfWork, EfCoreUnitOfWork<TDbContext>>();

        return builder;
    }
}
