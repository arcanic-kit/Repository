using System.Diagnostics.CodeAnalysis;

namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// Finds the interfaces a repository class is registered as.
/// </summary>
internal static class RepositoryInterfaces
{
    /// <summary>
    /// Gets the interfaces of <paramref name="repositoryType"/> that are, or extend, a closed <see cref="IRepository{TAggregate, TId}"/>:
    /// for <c>ProductRepository : EfCoreRepository&lt;AppDbContext, Product, Guid&gt;, IProductRepository</c>,
    /// both <c>IRepository&lt;Product, Guid&gt;</c> and <c>IProductRepository</c>.
    /// </summary>
    /// <param name="repositoryType">The repository class.</param>
    /// <returns>The interfaces, empty when the class is not a repository.</returns>
    public static Type[] Of([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type repositoryType)
    {
        // GetInterfaces lists the inherited interfaces too, so the closed IRepository<,> is among them.
        var interfaces = repositoryType.GetInterfaces();
        var repositories = Array.FindAll(interfaces, IsRepository);

        return repositories.Length == 0
            ? []
            : Array.FindAll(interfaces, candidate => Array.Exists(repositories, repository => repository.IsAssignableFrom(candidate)));
    }

    private static bool IsRepository(Type interfaceType) =>
        interfaceType.IsGenericType && interfaceType.GetGenericTypeDefinition() == typeof(IRepository<,>);
}
