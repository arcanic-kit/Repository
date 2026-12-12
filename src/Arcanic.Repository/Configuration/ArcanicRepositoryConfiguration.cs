using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Configuration;

/// <summary>
/// Configures how repositories are registered in the dependency injection container.
/// </summary>
public class ArcanicRepositoryConfiguration
{
    /// <summary>
    /// Gets or sets the lifetime of the registered repositories. Defaults to <see cref="ServiceLifetime.Scoped"/>.
    /// </summary>
    /// <remarks>
    /// A repository holds the scope's session (its <c>DbContext</c> or connection), so it can't be a <see cref="ServiceLifetime.Singleton"/>.
    /// </remarks>
    public ServiceLifetime RepositoryLifetime { get; set; } = ServiceLifetime.Scoped;

    /// <summary>
    /// Gets or sets a value indicating whether assembly scanning also registers internal repository classes.
    /// Defaults to <see langword="true"/>: repositories usually live, internal, in an infrastructure project.
    /// </summary>
    public bool IncludeInternalTypes { get; set; } = true;

    /// <summary>
    /// Checks that the configuration is valid.
    /// </summary>
    /// <exception cref="InvalidOperationException">The configuration is not valid.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(RepositoryLifetime))
        {
            throw new InvalidOperationException($"'{RepositoryLifetime}' is not a valid repository lifetime.");
        }

        if (RepositoryLifetime == ServiceLifetime.Singleton)
        {
            throw new InvalidOperationException(
                "Repositories can't be singletons: they hold the scope's DbContext or connection. Set RepositoryLifetime to Scoped or Transient.");
        }
    }
}
