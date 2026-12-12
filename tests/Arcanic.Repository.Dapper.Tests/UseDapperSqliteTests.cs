using Arcanic.Repository.Dapper.Tests.Data;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

// An application on Dapper alone, on SQLite: AddArcanicRepository().UseDapperSqlite(connectionString).
public sealed class UseDapperSqliteTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("0ebfa768-5893-42a9-b22b-7bf501a9bf21");

    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task UseDapperSqlite_MakesASqliteConnectionTheSession()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();

        // Act
        var connection = await session.GetOpenConnectionAsync(CancellationToken);

        // Assert
        Assert.IsType<SqliteConnection>(connection);
        Assert.Equal(typeof(SqliteConnection), session.ContextType);
    }

    [Fact]
    public async Task UseDapperSqlite_StagedWrite_SavesAGuidAsEntityFrameworkCoreWouldAndReadsItBack()
    {
        // Arrange
        _database.Execute("CREATE TABLE Tag (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL)");
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        session.Stage((connection, transaction, cancellationToken) => connection.ExecuteAsync(
            new CommandDefinition("INSERT INTO Tag (Id, Name) VALUES (@Id, 'vip')", new { Id }, transaction, cancellationToken: cancellationToken)));

        // Act
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken);

        // Assert: stored as uppercase text, and found by the Guid.
        Assert.Equal(1, _database.Count("Tag", "Id = '0EBFA768-5893-42A9-B22B-7BF501A9BF21'"));
        var connection = await session.GetOpenConnectionAsync(CancellationToken);
        Assert.Equal("vip", await connection.ExecuteScalarAsync<string>(
            new CommandDefinition("SELECT Name FROM Tag WHERE Id = @Id", new { Id }, cancellationToken: CancellationToken)));
    }

    [Fact]
    public void UseDapperSqlite_WithAConfiguration_RunsIt()
    {
        // Arrange
        var configured = false;

        // Act
        new ServiceCollection().AddArcanicRepository().UseDapperSqlite(_database.ConnectionString, _ => configured = true);

        // Assert
        Assert.True(configured);
    }

    [Fact]
    public void UseDapperSqlite_NextToEntityFrameworkCore_Throws()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository().UseEntityFrameworkCore<StoreDbContext>();

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => builder.UseDapperSqlite(_database.ConnectionString));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void UseDapperSqlite_NoConnectionString_Throws(string? connectionString)
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository();

        // Act & Assert
        Assert.ThrowsAny<ArgumentException>(() => builder.UseDapperSqlite(connectionString!));
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddArcanicRepository().UseDapperSqlite(_database.ConnectionString);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
