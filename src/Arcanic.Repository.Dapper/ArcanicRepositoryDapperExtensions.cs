using System.Data.Common;
using Arcanic.Repository.Configuration;
using Arcanic.Repository.Dapper.Internal;

namespace Arcanic.Repository;

/// <summary>
/// Adds Dapper repositories to the unit of work.
/// </summary>
public static class ArcanicRepositoryDapperExtensions
{
    /// <summary>
    /// Runs the Dapper repositories on the database session chosen by another call, such as
    /// <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c>: they use its connection and current transaction, and their staged
    /// writes are saved with its changes.
    /// </summary>
    /// <remarks>
    /// For an application on Dapper alone, call <see cref="UseDapper{TConnection}(IArcanicRepositoryBuilder, Func{IServiceProvider, TConnection}, Action{DapperConfiguration}?)"/>
    /// instead, which makes Dapper the session.
    /// </remarks>
    /// <param name="builder">The builder.</param>
    /// <param name="configure">Configures Dapper, such as its type handlers. Optional.</param>
    /// <returns>The builder.</returns>
    public static IArcanicRepositoryBuilder UseDapper(this IArcanicRepositoryBuilder builder, Action<DapperConfiguration>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        Configure(configure);
        return builder;
    }

    /// <summary>
    /// Makes a connection of each scope's own the database session, for an application on Dapper alone:
    /// <see cref="IUnitOfWork.SaveChangesAsync"/> runs the writes the repositories staged in one transaction.
    /// </summary>
    /// <remarks>
    /// The connection is created on first use and disposed with the scope. Next to Entity Framework Core, call
    /// <c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c> then <see cref="UseDapper(IArcanicRepositoryBuilder, Action{DapperConfiguration}?)"/>
    /// instead: Dapper repositories then run on the <c>DbContext</c>'s connection, and their writes are saved with its changes.
    /// </remarks>
    /// <typeparam name="TConnection">The connection type, such as <c>SqlConnection</c> or <c>NpgsqlConnection</c>.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionFactory">Creates the connection of a scope, from the scope's services. The session owns it.</param>
    /// <param name="configure">Configures Dapper, such as its type handlers. Optional.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Another session is already registered.</exception>
    public static IArcanicRepositoryBuilder UseDapper<TConnection>(
        this IArcanicRepositoryBuilder builder,
        Func<IServiceProvider, TConnection> connectionFactory,
        Action<DapperConfiguration>? configure = null)
        where TConnection : DbConnection
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connectionFactory);

        builder.UseDbSession(services => new DapperDbSession<TConnection>(services, connectionFactory));
        Configure(configure);
        return builder;
    }

    private static void Configure(Action<DapperConfiguration>? configure)
    {
        if (configure is null)
        {
            return;
        }

        var configuration = new DapperConfiguration();
        configure(configuration);
        configuration.Apply();
    }
}
