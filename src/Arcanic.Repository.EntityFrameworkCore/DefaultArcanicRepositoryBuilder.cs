using Arcanic.Repository.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository;

/// <summary>
/// The default implementation of <see cref="IArcanicRepositoryBuilder"/>.
/// </summary>
public class DefaultArcanicRepositoryBuilder : IArcanicRepositoryBuilder
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultArcanicRepositoryBuilder"/> class.
    /// </summary>
    /// <param name="services">The service collection to register repositories in.</param>
    /// <param name="configuration">The registration configuration.</param>
    /// <exception cref="InvalidOperationException"><paramref name="configuration"/> is not valid.</exception>
    public DefaultArcanicRepositoryBuilder(IServiceCollection services, ArcanicRepositoryConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        configuration.Validate();

        Services = services;
        Configuration = configuration;
    }

    /// <inheritdoc />
    public IServiceCollection Services { get; }

    /// <inheritdoc />
    public ArcanicRepositoryConfiguration Configuration { get; }
}
