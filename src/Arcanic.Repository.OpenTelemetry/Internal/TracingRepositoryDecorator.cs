using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Arcanic.Repository.Diagnostics;

namespace Arcanic.Repository.OpenTelemetry.Internal;

/// <summary>
/// Wraps every repository derived from <see cref="EfCoreRepository{TDbContext, TAggregate, TId}"/> or
/// <see cref="EfCoreReadRepository{TDbContext, TAggregate, TId}"/>, when resolved through one of its interfaces, in a
/// <see cref="TracingRepositoryProxy"/>. Registered by <c>AddTelemetry()</c>.
/// </summary>
/// <remarks>
/// <see cref="DispatchProxy"/> generates the proxy type at runtime: where that's not supported (Native AOT), the
/// repository is returned as it is, and only its built-in reads and the saves are traced.
/// </remarks>
internal sealed class TracingRepositoryDecorator : RepositoryDecorator
{
    private static readonly ConcurrentDictionary<Type, RepositoryInfo?> Repositories = new();

    /// <inheritdoc />
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification =
        "The service type is a repository interface the application resolves, so the trimmer keeps the members it calls, and the proxy implements the interface as it was kept.")]
    public override object Decorate(Type serviceType, object repository)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported
            || Repositories.GetOrAdd(repository.GetType(), RepositoryInfo.Of) is not { } info)
        {
            return repository;
        }

        var proxy = (TracingRepositoryProxy)DispatchProxy.Create(serviceType, typeof(TracingRepositoryProxy));
        proxy.Initialize(repository, info);
        return proxy;
    }
}

/// <summary>
/// The side and the aggregate of a repository class.
/// </summary>
internal sealed record RepositoryInfo(RepositoryKind Kind, Type AggregateType)
{
    /// <summary>
    /// The side and aggregate of <paramref name="repositoryType"/>, from the base class it derives from; <see langword="null"/>
    /// when it derives from neither <c>EfCoreRepository</c> nor <c>EfCoreReadRepository</c>.
    /// </summary>
    public static RepositoryInfo? Of(Type repositoryType)
    {
        for (var type = repositoryType.BaseType; type is not null; type = type.BaseType)
        {
            if (!type.IsGenericType)
            {
                continue;
            }

            var definition = type.GetGenericTypeDefinition();

            if (definition == typeof(EfCoreRepository<,,>))
            {
                return new RepositoryInfo(RepositoryKind.Write, type.GetGenericArguments()[1]);
            }

            if (definition == typeof(EfCoreReadRepository<,,>))
            {
                return new RepositoryInfo(RepositoryKind.Read, type.GetGenericArguments()[1]);
            }
        }

        return null;
    }
}
