using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// The decorators that wrap repositories resolved through their interfaces. The source generator of
/// Arcanic.Repository.OpenTelemetry registers one per interface of each repository; without it, the interfaces resolve
/// the repository itself.
/// </summary>
internal static class RepositoryDecorators
{
    private static readonly ConcurrentDictionary<(Type Service, Type Repository), Func<object, object>> Decorators = new();

    internal static void Register(Type serviceType, Type repositoryType, Func<object, object> decorate) =>
        Decorators[(serviceType, repositoryType)] = decorate;

    /// <summary>
    /// Runs the module initializer of the assembly that declares <paramref name="repositoryType"/>, where the generated
    /// code registers its decorators, so they're known before the first resolution.
    /// </summary>
    internal static void EnsureRegistered(Type repositoryType) =>
        RuntimeHelpers.RunModuleConstructor(repositoryType.Module.ModuleHandle);

    /// <summary>
    /// The repository registered as <paramref name="repositoryType"/>, wrapped in its decorator for
    /// <paramref name="serviceType"/> when one is registered.
    /// </summary>
    internal static object Resolve(IServiceProvider provider, Type serviceType, Type repositoryType)
    {
        var repository = provider.GetRequiredService(repositoryType);

        return Decorators.TryGetValue((serviceType, repositoryType), out var decorate)
            ? decorate(repository)
            : repository;
    }
}
