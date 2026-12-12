using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.Internal;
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
                $"'{repositoryType}' implements neither IRepository<TAggregate, TId> nor IReadRepository<TAggregate, TId>. Derive it from a base repository, such as EfCoreRepository<TDbContext, TAggregate, TId> or DapperReadRepository<TAggregate, TId>.");
        }

        Register(builder, repositoryType, serviceTypes);
        return builder;
    }

    /// <summary>
    /// Makes <typeparamref name="TSession"/> the database session of each scope: the connection the repositories share,
    /// and what <see cref="IUnitOfWork.SaveChangesAsync"/> saves through.
    /// </summary>
    /// <remarks>
    /// <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> calls it; call it yourself to plug in another data access
    /// technology. An application has one session: registering the same one again is harmless. It replaces Dapper's own
    /// connection (<c>UseDapper(connectionFactory)</c>), which then serves the read repositories only.
    /// </remarks>
    /// <typeparam name="TSession">The session, created once per scope by the container.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseDbSession<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSession>(this IArcanicRepositoryBuilder builder)
        where TSession : class, IDbSession
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.UseDbSession(typeof(TSession), ServiceDescriptor.Scoped<TSession, TSession>(), isFallback: false);
    }

    /// <summary>
    /// Makes the session <paramref name="factory"/> creates the database session of each scope: the connection the
    /// repositories share, and what <see cref="IUnitOfWork.SaveChangesAsync"/> saves through.
    /// </summary>
    /// <remarks>An application has one session: registering the same session type again is harmless.</remarks>
    /// <typeparam name="TSession">The session type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="factory">Creates the session of a scope, from the scope's services.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseDbSession<TSession>(this IArcanicRepositoryBuilder builder, Func<IServiceProvider, TSession> factory)
        where TSession : class, IDbSession
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(factory);

        return builder.UseDbSession(typeof(TSession), ServiceDescriptor.Scoped(factory), isFallback: false);
    }

    /// <summary>
    /// Registers a session (Dapper's own connection) that the unit of work saves through only when no other session is
    /// chosen, before or after this call. For add-on packages: applications call <c>UseDapper</c> or
    /// <see cref="UseDbSession{TSession}(IArcanicRepositoryBuilder)"/>.
    /// </summary>
    /// <typeparam name="TSession">The session type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="factory">Creates the session of a scope, from the scope's services.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">A fallback session of another type is already registered.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IArcanicRepositoryBuilder UseFallbackDbSession<TSession>(this IArcanicRepositoryBuilder builder, Func<IServiceProvider, TSession> factory)
        where TSession : class, IDbSession
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(factory);

        return builder.UseDbSession(typeof(TSession), ServiceDescriptor.Scoped(factory), isFallback: true);
    }

    /// <summary>
    /// Gives the read repositories a connection of their own, next to a session chosen by another call. A fallback
    /// session already runs on it. For add-on packages: applications call <c>UseDapper</c>.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionType">The connection's type, which tells two registrations apart.</param>
    /// <param name="connectionFactory">Creates the connection of a scope, from the scope's services.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">A read connection of another type is already registered.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IArcanicRepositoryBuilder UseReadConnection(this IArcanicRepositoryBuilder builder, Type connectionType, Func<IServiceProvider, DbConnection> connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connectionType);
        ArgumentNullException.ThrowIfNull(connectionFactory);

        DbSessionRegistration.Of(builder.Services).UseReadConnection(connectionType, connectionFactory);
        return builder;
    }

    private static IArcanicRepositoryBuilder UseDbSession(this IArcanicRepositoryBuilder builder, Type sessionType, ServiceDescriptor session, bool isFallback)
    {
        DbSessionRegistration.Of(builder.Services).UseSession(sessionType, isFallback);

        // The session is resolved as itself; IDbSession resolves the one the registration chose.
        builder.Services.TryAdd(session);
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
