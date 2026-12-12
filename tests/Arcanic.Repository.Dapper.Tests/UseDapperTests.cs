using System.Data;
using Arcanic.Repository.Dapper.Tests.Data;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

public sealed class UseDapperTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task UseDapper_AfterEntityFrameworkCore_ReadsOnTheDbContextsConnection()
    {
        // Arrange
        await using var provider = _database.BuildMixedProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();

        // Act
        var readConnection = await session.GetOpenReadConnectionAsync(CancellationToken);

        // Assert
        Assert.Equal(typeof(StoreDbContext), session.ContextType);
        Assert.Same(dbContext.Database.GetDbConnection(), readConnection);
    }

    [Fact]
    public async Task UseDapper_WithATypeHandler_MapsTheTypeThroughIt()
    {
        // Arrange
        new ServiceCollection().AddArcanicRepository().UseDapper(static dapper => dapper.AddTypeHandler(new TagHandler()));
        await using var connection = new SqliteConnection(_database.ConnectionString);

        // Act
        var tag = await connection.QuerySingleAsync<Tag>("SELECT @tag", new { tag = new Tag("vip") });

        // Assert: written through SetValue, read back through Parse.
        Assert.Equal(new Tag("vip!"), tag);
    }

    [Fact]
    public async Task UseDapper_WithAConnectionAndATypeHandler_MakesDapperTheSessionAndMapsTheType()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddArcanicRepository()
            .UseDapper(_ => new SqliteConnection(_database.ConnectionString), static dapper => dapper.AddTypeHandler(new TagHandler()));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();

        // Act
        var connection = await session.GetOpenConnectionAsync(CancellationToken);
        var tag = await connection.QuerySingleAsync<Tag>("SELECT 'new'");

        // Assert
        Assert.Equal(typeof(SqliteConnection), session.ContextType);
        Assert.Equal(new Tag("new"), tag);
    }

    [Fact]
    public void UseDapper_NullArguments_Throw()
    {
        // Arrange
        var builder = new ServiceCollection().AddArcanicRepository();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => ArcanicRepositoryDapperExtensions.UseDapper(null!));
        Assert.Throws<ArgumentNullException>(() => builder.UseDapper<SqliteConnection>(null!));
        Assert.Throws<ArgumentNullException>(() => builder.UseDapper(dapper => dapper.AddTypeHandler<Tag>(null!)));
    }

    // A type only these tests map, so the process-wide handler changes nothing for the other tests.
    private sealed record Tag(string Value);

    private sealed class TagHandler : SqlMapper.TypeHandler<Tag>
    {
        public override void SetValue(IDbDataParameter parameter, Tag? value)
        {
            parameter.DbType = DbType.String;
            parameter.Value = value!.Value + "!";
        }

        public override Tag? Parse(object value) => new((string)value);
    }
}
