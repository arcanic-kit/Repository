using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Wraps the repositories resolved through their interfaces. Arcanic.Repository.OpenTelemetry registers one, which
/// traces every call; without it, the interfaces resolve the repository itself.
/// </summary>
internal abstract class RepositoryDecorator
{
    /// <summary>
    /// Wraps <paramref name="repository"/>, resolved for <paramref name="serviceType"/>, or returns it as it is.
    /// </summary>
    /// <param name="serviceType">The repository interface being resolved.</param>
    /// <param name="repository">The repository, an instance of its class.</param>
    /// <returns>An object implementing <paramref name="serviceType"/>.</returns>
    public abstract object Decorate(Type serviceType, object repository);

    /// <summary>
    /// The repository registered as <paramref name="repositoryType"/>, decorated for <paramref name="serviceType"/>
    /// when a decorator is registered.
    /// </summary>
    internal static object Resolve(IServiceProvider provider, Type serviceType, Type repositoryType)
    {
        var repository = provider.GetRequiredService(repositoryType);

        return provider.GetService<RepositoryDecorator>() is { } decorator
            ? decorator.Decorate(serviceType, repository)
            : repository;
    }
}
