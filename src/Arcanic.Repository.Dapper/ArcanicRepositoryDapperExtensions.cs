using System.Data.Common;
using Arcanic.Repository.Dapper.Internal;

namespace Arcanic.Repository;

/// <summary>
/// Registers Dapper as the database session of the unit of work.
/// </summary>
public static class ArcanicRepositoryDapperExtensions
{
    /// <summary>
    /// Makes a connection of each scope's own the database session, for an application on Dapper alone:
    /// <see cref="IUnitOfWork.SaveChangesAsync"/> runs the writes the repositories staged in one transaction.
    /// </summary>
    /// <remarks>
    /// The connection is created on first use and disposed with the scope. Next to Entity Framework Core, call
    /// <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> instead: Dapper repositories then run on the <c>DbContext</c>'s
    /// connection, and their writes are saved with its changes.
    /// </remarks>
    /// <typeparam name="TConnection">The connection type, such as <c>SqlConnection</c> or <c>NpgsqlConnection</c>.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionFactory">Creates the connection of a scope, from the scope's services. The session owns it.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseDapper<TConnection>(this IArcanicRepositoryBuilder builder, Func<IServiceProvider, TConnection> connectionFactory)
        where TConnection : DbConnection
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connectionFactory);

        return builder.UseDbSession(services => new DapperDbSession<TConnection>(services, connectionFactory));
    }
}
