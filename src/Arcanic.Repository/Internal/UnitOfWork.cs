using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Internal;

/// <summary>
/// The <see cref="IUnitOfWork"/> of a scope: hands out the scope's repositories, and saves through the scope's
/// <see cref="IDbSession"/> what they staged.
/// </summary>
/// <param name="services">The services of the current scope, which resolve the repositories and the session.</param>
internal sealed class UnitOfWork(IServiceProvider services) : IUnitOfWork
{
    private IDbSession? _session;

    // Resolved on first save, so a scope that only gets repositories needs no session.
    private IDbSession Session => _session ??= services.GetService<IDbSession>()
        ?? throw new InvalidOperationException(
            "No database session is registered for the unit of work. Call UseEntityFrameworkCore<TDbContext>() (package Arcanic.Repository.EntityFrameworkCore) or UseDapper(...) (package Arcanic.Repository.Dapper) on the builder returned by AddArcanicRepository(), or use AddArcanicRepository<TDbContext>().");

    /// <inheritdoc />
    public TRepository GetRepository<TRepository>()
        where TRepository : class, IRepository =>
        services.GetService<TRepository>()
            ?? throw new InvalidOperationException(
                $"No repository is registered for '{typeof(TRepository)}'. Register it with AddRepositoriesFromAssembly or AddRepository<T> on the builder returned by AddArcanicRepository.");

    /// <inheritdoc />
    /// <remarks>When telemetry listens, the save runs inside a <c>SaveChanges {Context}</c> span.</remarks>
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var session = Session;

        return RepositoryTelemetry.IsSaveEnabled
            ? TraceSaveChangesAsync(session, cancellationToken)
            : session.SaveChangesAsync(cancellationToken);
    }

    // The traced path is its own method, so the closure is only allocated when telemetry listens.
    private static Task<int> TraceSaveChangesAsync(IDbSession session, CancellationToken cancellationToken) =>
        RepositoryTelemetry.TraceSaveAsync(session.ContextType, () => session.SaveChangesAsync(cancellationToken), cancellationToken);
}
