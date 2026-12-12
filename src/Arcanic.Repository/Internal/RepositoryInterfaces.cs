using System.Diagnostics.CodeAnalysis;
using Arcanic.Repository.Abstractions;

namespace Arcanic.Repository.Internal;

/// <summary>
/// Finds the interfaces a repository class is registered as.
/// </summary>
internal static class RepositoryInterfaces
{
    /// <summary>
    /// Gets the interfaces of <paramref name="repositoryType"/> that are, or extend, a closed <see cref="IRepository{TAggregate, TId}"/>
    /// or <see cref="IReadRepository{TAggregate, TId}"/>: for <c>ProductRepository : EfCoreRepository&lt;AppDbContext, Product, Guid&gt;, IProductRepository</c>,
    /// both <c>IRepository&lt;Product, Guid&gt;</c> and <c>IProductRepository</c>. The non-generic <see cref="IRepository"/> marker is never one of them.
    /// </summary>
    /// <param name="repositoryType">The repository class.</param>
    /// <returns>The interfaces, empty when the class is not a repository.</returns>
    public static Type[] Of([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type repositoryType)
    {
        // GetInterfaces lists the inherited interfaces too, so the closed IRepository<,> or IReadRepository<,> is among them.
        var interfaces = repositoryType.GetInterfaces();
        var repositories = Array.FindAll(interfaces, IsRepository);

        return repositories.Length == 0
            ? []
            : Array.FindAll(interfaces, candidate => Array.Exists(repositories, repository => repository.IsAssignableFrom(candidate)));
    }

    private static bool IsRepository(Type interfaceType)
    {
        if (!interfaceType.IsGenericType)
        {
            return false;
        }

        var definition = interfaceType.GetGenericTypeDefinition();
        return definition == typeof(IRepository<,>) || definition == typeof(IReadRepository<,>);
    }
}
