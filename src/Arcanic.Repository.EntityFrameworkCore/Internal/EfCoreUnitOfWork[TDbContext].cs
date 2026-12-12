using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// The <see cref="IUnitOfWork"/> of a <typeparamref name="TDbContext"/>: saves what its repositories staged in its change tracker.
/// </summary>
/// <typeparam name="TDbContext">The context the repositories stage their changes in.</typeparam>
/// <param name="dbContext">The context of the current scope.</param>
internal sealed class EfCoreUnitOfWork<TDbContext>(TDbContext dbContext) : IUnitOfWork
    where TDbContext : DbContext
{
    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
