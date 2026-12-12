using System.Data;
using Arcanic.Repository.Dapper.Tests.Data;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

public sealed class SqliteGuidTypeHandlerTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("fea218a1-e7ea-459d-9daf-23c9fb3733e9");

    private readonly SqliteDatabase _database = new();
    private readonly SqliteGuidTypeHandler _handler = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public void SetValue_SendsUppercaseText()
    {
        // Arrange
        var parameter = new SqliteParameter();

        // Act
        _handler.SetValue(parameter, Id);

        // Assert
        Assert.Equal(DbType.String, parameter.DbType);
        Assert.Equal("FEA218A1-E7EA-459D-9DAF-23C9FB3733E9", parameter.Value);
    }

    [Fact]
    public void Parse_TextInAnyCaseBlobOrGuid_ReturnsTheGuid()
    {
        // Act & Assert
        Assert.Equal(Id, _handler.Parse("FEA218A1-E7EA-459D-9DAF-23C9FB3733E9"));
        Assert.Equal(Id, _handler.Parse("fea218a1-e7ea-459d-9daf-23c9fb3733e9"));
        Assert.Equal(Id, _handler.Parse(Id.ToByteArray()));
        Assert.Equal(Id, _handler.Parse(Id));
    }

    [Fact]
    public void Parse_NeitherTextNorBlob_Throws() =>
        Assert.Throws<InvalidCastException>(() => _handler.Parse(42L));

    [Fact]
    public async Task AddSqliteTypeHandlers_FindsARowByTheGuidEntityFrameworkCoreWrote()
    {
        // Arrange: a row as EF Core writes it on SQLite.
        _database.Execute("CREATE TABLE Product (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL)");
        _database.Execute("INSERT INTO Product (Id, Name) VALUES ('FEA218A1-E7EA-459D-9DAF-23C9FB3733E9', 'Keyboard')");
        new ServiceCollection().AddArcanicRepository().UseDapper(static dapper => dapper.AddSqliteTypeHandlers());
        await using var connection = new SqliteConnection(_database.ConnectionString);

        // Act
        var product = await connection.QuerySingleOrDefaultAsync<ProductRow>(
            new CommandDefinition("SELECT Id, Name FROM Product WHERE Id = @id", new { id = Id }, cancellationToken: CancellationToken));

        // Assert
        Assert.NotNull(product);
        Assert.Equal(Id, product.Id);
        Assert.Equal("Keyboard", product.Name);
    }

    private sealed class ProductRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }
}
