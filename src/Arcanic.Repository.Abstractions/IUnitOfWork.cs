namespace Arcanic.Repository;

/// <summary>
/// Commits the changes staged through the repositories of the current scope, all at once.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Saves every change staged since the last save (added, changed and removed aggregates) in a single transaction.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task whose result is the number of rows written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
