using System.Data.Common;
using Arcanic.Repository.Abstractions;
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
    /// For a connection of Dapper's own, on Dapper alone or for the read repositories next to EF Core, call
    /// <see cref="UseDapper{TConnection}(IArcanicRepositoryBuilder, Func{IServiceProvider, TConnection}, Action{DapperConfiguration}?)"/> instead.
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
    /// Gives the Dapper repositories a connection of their own, created per scope from <paramref name="connectionFactory"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On Dapper alone, the connection is the database session: <see cref="IUnitOfWork.SaveChangesAsync"/> runs the
    /// writes the repositories staged on it, in one transaction.
    /// </para>
    /// <para>
    /// Next to Entity Framework Core (<c>UseEntityFrameworkCore&lt;TDbContext&gt;()</c>, before or after this call), the
    /// unit of work saves through the <c>DbContext</c>, and the connection serves the read repositories
    /// (<see cref="DapperReadRepository{TAggregate, TId}"/>) only: they read outside the <c>DbContext</c>'s
    /// transaction, so they don't see its uncommitted changes. Dapper write repositories keep the <c>DbContext</c>'s
    /// connection, so their writes commit with its changes. To read on the <c>DbContext</c>'s connection too, call
    /// <see cref="UseDapper(IArcanicRepositoryBuilder, Action{DapperConfiguration}?)"/> instead.
    /// </para>
    /// <para>The connection is created and opened on first use, and disposed with the scope.</para>
    /// </remarks>
    /// <typeparam name="TConnection">The connection type, such as <c>SqlConnection</c> or <c>NpgsqlConnection</c>.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionFactory">Creates the connection of a scope, from the scope's services. The session owns it.</param>
    /// <param name="configure">Configures Dapper, such as its type handlers. Optional.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Dapper already has a connection of another type.</exception>
    public static IArcanicRepositoryBuilder UseDapper<TConnection>(
        this IArcanicRepositoryBuilder builder,
        Func<IServiceProvider, TConnection> connectionFactory,
        Action<DapperConfiguration>? configure = null)
        where TConnection : DbConnection
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connectionFactory);

        // The session if no other is chosen, in any order; the read connection next to one.
        builder
            .UseReadConnection(typeof(TConnection), connectionFactory)
            .UseFallbackDbSession(services => new DapperDbSession<TConnection>(services, connectionFactory));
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
