using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Configuration;
using Arcanic.Repository.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Arcanic.Repository;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register Arcanic repositories.
/// </summary>
public static class ArcanicRepositoryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> and starts registering repositories, with the default configuration
    /// (scoped repositories, internal classes included).
    /// </summary>
    /// <remarks>
    /// Choose the database session next, with <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> or <c>UseDapper(...)</c>.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <returns>A builder to choose the session and register repositories, for example with <c>AddRepositoriesFromAssembly</c>.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository(this IServiceCollection services) =>
        services.AddArcanicRepository(new ArcanicRepositoryConfiguration());

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> and starts registering repositories, with a custom configuration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configures the registration.</param>
    /// <returns>A builder to choose the session and register repositories.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository(this IServiceCollection services, Action<ArcanicRepositoryConfiguration> configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var serviceConfig = new ArcanicRepositoryConfiguration();
        configuration.Invoke(serviceConfig);

        return services.AddArcanicRepository(serviceConfig);
    }

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> and starts registering repositories, with the specified configuration instance.
    /// </summary>
    /// <remarks>One unit of work is registered per application: calling this again is harmless.</remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The registration configuration.</param>
    /// <returns>A builder to choose the session and register repositories.</returns>
    public static DefaultArcanicRepositoryBuilder AddArcanicRepository(this IServiceCollection services, ArcanicRepositoryConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = new DefaultArcanicRepositoryBuilder(services, configuration);

        services.TryAddScoped<IUnitOfWork, UnitOfWork>();

        return builder;
    }
}
