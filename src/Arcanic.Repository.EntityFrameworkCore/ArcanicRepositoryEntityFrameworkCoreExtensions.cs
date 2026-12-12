using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Configuration;
using Arcanic.Repository.EntityFrameworkCore.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository;

/// <summary>
/// Registers Entity Framework Core as the database session of the unit of work.
/// </summary>
public static class ArcanicRepositoryEntityFrameworkCoreExtensions
{
    /// <summary>
    /// Makes the scope's <typeparamref name="TDbContext"/> the database session: <see cref="IUnitOfWork.SaveChangesAsync"/>
    /// saves its changes, and Dapper repositories run on its connection and transaction, their staged writes saved with
    /// its changes in one transaction.
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseEntityFrameworkCore<TDbContext>(this IArcanicRepositoryBuilder builder)
        where TDbContext : DbContext =>
        builder.UseDbSession<EfCoreDbSession<TDbContext>>();

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> over <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with the default configuration (scoped repositories, internal classes included). The same as
    /// <c>AddArcanicRepository().UseEntityFrameworkCore&lt;TDbContext&gt;()</c>.
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>A builder to register repositories, for example with <c>AddRepositoriesFromAssembly</c>.</returns>
    public static IArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext =>
        services.AddArcanicRepository().UseEntityFrameworkCore<TDbContext>();

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> over <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with a custom configuration.
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configures the registration.</param>
    /// <returns>A builder to register repositories.</returns>
    public static IArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services, Action<ArcanicRepositoryConfiguration> configuration)
        where TDbContext : DbContext =>
        services.AddArcanicRepository(configuration).UseEntityFrameworkCore<TDbContext>();

    /// <summary>
    /// Registers the <see cref="IUnitOfWork"/> over <typeparamref name="TDbContext"/> and starts registering repositories,
    /// with the specified configuration instance.
    /// </summary>
    /// <remarks>The context itself is registered by the application, for example with <c>AddDbContext</c>.</remarks>
    /// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The registration configuration.</param>
    /// <returns>A builder to register repositories.</returns>
    public static IArcanicRepositoryBuilder AddArcanicRepository<TDbContext>(this IServiceCollection services, ArcanicRepositoryConfiguration configuration)
        where TDbContext : DbContext =>
        services.AddArcanicRepository(configuration).UseEntityFrameworkCore<TDbContext>();
}
