using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.EntityFrameworkCore.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Arcanic.Repository;

/// <summary>
/// Repository registration methods of <see cref="IArcanicRepositoryBuilder"/>.
/// </summary>
/// <remarks>
/// Each repository is registered as its own class and as every interface it implements that is, or extends,
/// <see cref="IRepository{TAggregate, TId}"/> or <see cref="IReadRepository{TAggregate, TId}"/>; the interfaces resolve the class, so they share one instance per scope.
/// Registering a repository twice has no effect, and the first repository registered for an interface keeps it.
/// </remarks>
public static class ArcanicRepositoryBuilderExtensions
{
    private const DynamicallyAccessedMemberTypes RepositoryMembers =
        DynamicallyAccessedMemberTypes.Interfaces | DynamicallyAccessedMemberTypes.PublicConstructors;

    /// <summary>
    /// Registers every repository class of an assembly: the concrete classes that implement <see cref="IRepository{TAggregate, TId}"/> or <see cref="IReadRepository{TAggregate, TId}"/>.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="assembly">The assembly to scan.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    public static IArcanicRepositoryBuilder AddRepositoriesFromAssembly(this IArcanicRepositoryBuilder builder, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(assembly);

        foreach (var (repositoryType, serviceTypes) in RepositoryAssemblyScanner.Scan(assembly, builder.Configuration.IncludeInternalTypes))
        {
            Register(builder, repositoryType, serviceTypes);
        }

        return builder;
    }

    /// <summary>
    /// Registers every repository class of several assemblies.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="assemblies">The assemblies to scan.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    public static IArcanicRepositoryBuilder AddRepositoriesFromAssemblies(this IArcanicRepositoryBuilder builder, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        foreach (var assembly in assemblies)
        {
            builder.AddRepositoriesFromAssembly(assembly);
        }

        return builder;
    }

    /// <summary>
    /// Registers every repository class of the assembly that contains a type.
    /// </summary>
    /// <typeparam name="TMarker">A type of the assembly to scan.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    public static IArcanicRepositoryBuilder AddRepositoriesFromAssemblyContaining<TMarker>(this IArcanicRepositoryBuilder builder) =>
        builder.AddRepositoriesFromAssemblyContaining(typeof(TMarker));

    /// <summary>
    /// Registers every repository class of the assembly that contains a type.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="type">A type of the assembly to scan.</param>
    /// <returns>The builder.</returns>
    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    public static IArcanicRepositoryBuilder AddRepositoriesFromAssemblyContaining(this IArcanicRepositoryBuilder builder, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return builder.AddRepositoriesFromAssembly(type.Assembly);
    }

    /// <summary>
    /// Registers one repository, as its own class and as each of its repository interfaces.
    /// </summary>
    /// <typeparam name="TRepository">The repository class, which implements <see cref="IRepository{TAggregate, TId}"/> or <see cref="IReadRepository{TAggregate, TId}"/>.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException"><typeparamref name="TRepository"/> is abstract or implements neither <see cref="IRepository{TAggregate, TId}"/> nor <see cref="IReadRepository{TAggregate, TId}"/>.</exception>
    public static IArcanicRepositoryBuilder AddRepository<[DynamicallyAccessedMembers(RepositoryMembers)] TRepository>(this IArcanicRepositoryBuilder builder)
        where TRepository : class
    {
        ArgumentNullException.ThrowIfNull(builder);

        var repositoryType = typeof(TRepository);

        if (repositoryType.IsAbstract)
        {
            throw new InvalidOperationException($"'{repositoryType}' is abstract. Register the concrete repository class that derives from it.");
        }

        var serviceTypes = RepositoryInterfaces.Of(repositoryType);

        if (serviceTypes.Length == 0)
        {
            throw new InvalidOperationException(
                $"'{repositoryType}' implements neither IRepository<TAggregate, TId> nor IReadRepository<TAggregate, TId>. Derive it from EfCoreRepository<TDbContext, TAggregate, TId> or EfCoreReadRepository<TDbContext, TAggregate, TId>.");
        }

        Register(builder, repositoryType, serviceTypes);
        return builder;
    }

    private static void Register(
        IArcanicRepositoryBuilder builder,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type repositoryType,
        Type[] serviceTypes)
    {
        var lifetime = builder.Configuration.RepositoryLifetime;

        builder.Services.TryAdd(ServiceDescriptor.Describe(repositoryType, repositoryType, lifetime));
        RepositoryDecorators.EnsureRegistered(repositoryType);

        foreach (var serviceType in serviceTypes)
        {
            // The interfaces resolve the class, so they share its instance. With Arcanic.Repository.OpenTelemetry, its
            // source generator registers a tracing decorator for each of them.
            builder.Services.TryAdd(ServiceDescriptor.Describe(serviceType, provider => RepositoryDecorators.Resolve(provider, serviceType, repositoryType), lifetime));
        }
    }
}
