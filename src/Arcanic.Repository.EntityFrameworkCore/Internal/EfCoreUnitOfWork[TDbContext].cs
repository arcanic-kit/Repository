using Arcanic.Repository.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// The <see cref="IUnitOfWork"/> of a <typeparamref name="TDbContext"/>: hands out the scope's repositories and saves what
/// they staged in its change tracker.
/// </summary>
/// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
/// <param name="dbContext">The context of the current scope.</param>
/// <param name="services">The services of the current scope, which resolve the repositories over the same context.</param>
internal sealed class EfCoreUnitOfWork<TDbContext>(TDbContext dbContext, IServiceProvider services) : IUnitOfWork
    where TDbContext : DbContext
{
    /// <inheritdoc />
    public TRepository GetRepository<TRepository>()
        where TRepository : class, IRepository =>
        services.GetService<TRepository>()
            ?? throw new InvalidOperationException(
                $"No repository is registered for '{typeof(TRepository)}'. Register it with AddRepositoriesFromAssembly or AddRepository<T> on the builder returned by AddArcanicRepository.");

    /// <inheritdoc />
    /// <remarks>When telemetry listens, the save runs inside a <c>SaveChanges {DbContext}</c> span.</remarks>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        RepositoryTelemetry.IsSaveEnabled
            ? TraceSaveChangesAsync(cancellationToken)
            : dbContext.SaveChangesAsync(cancellationToken);

    // The traced path is its own method, so the closure is only allocated when telemetry listens.
    private Task<int> TraceSaveChangesAsync(CancellationToken cancellationToken) =>
        RepositoryTelemetry.TraceSaveAsync(typeof(TDbContext), () => dbContext.SaveChangesAsync(cancellationToken), cancellationToken);
}
