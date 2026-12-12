using Arcanic.Repository.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository;

/// <summary>
/// Registers repositories in the dependency injection container. Returned by <c>AddArcanicRepository</c>.
/// </summary>
public interface IArcanicRepositoryBuilder
{
    /// <summary>
    /// Gets the service collection the repositories are registered in.
    /// </summary>
    IServiceCollection Services { get; }

    /// <summary>
    /// Gets the registration configuration.
    /// </summary>
    ArcanicRepositoryConfiguration Configuration { get; }
}
