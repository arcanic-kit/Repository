using System.Diagnostics;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Dapper.Tests.Data;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests;

// The client spans of the SQL the Dapper repositories run, on the Arcanic.Repository.Sql source.
[Collection(TelemetryCollection.Name)]
public sealed class SqlTelemetryTests : IDisposable
{
    private readonly SqliteDatabase _database = new();
    private readonly TelemetryCollector _telemetry = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _telemetry.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task ReadRepositoryQuery_IsAClientSpanUnderTheCaller()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Ada')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var customerReadRepository = scope.ServiceProvider.GetRequiredService<ICustomerReadRepository>();
        using var parent = new Activity("Request").Start();

        // Act
        await customerReadRepository.ListNamesAsync(CancellationToken);

        // Assert
        var span = Assert.Single(SqlSpans());
        Assert.Equal("SELECT Customer", span.DisplayName);
        Assert.Equal(ActivityKind.Client, span.Kind);
        Assert.Equal(parent.SpanId, span.ParentSpanId);
        Assert.Equal("sqlite", span.GetTagItem("db.system.name"));
        Assert.Equal("main", span.GetTagItem("db.namespace"));
        Assert.Equal("SELECT", span.GetTagItem("db.operation.name"));
        Assert.Equal("Customer", span.GetTagItem("db.collection.name"));
        Assert.Equal("SELECT Name FROM Customer ORDER BY Name", span.GetTagItem("db.query.text"));
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
    }

    [Fact]
    public async Task BuiltInRead_IsTraced()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<ICustomerReadRepository>().CountAsync(CancellationToken);

        // Assert
        var span = Assert.Single(SqlSpans());
        Assert.Equal("SELECT COUNT(*) FROM Customer", span.GetTagItem("db.query.text"));
    }

    [Fact]
    public async Task StagedWrite_IsTracedUnderTheSave()
    {
        // Arrange
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(1, "Ada"), CancellationToken);
        Assert.Empty(SqlSpans());

        // Act
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert: the write runs in the save, so its span is a child of the save's.
        var span = Assert.Single(SqlSpans());
        Assert.Equal("INSERT Customer", span.DisplayName);
        Assert.Equal("INSERT", span.GetTagItem("db.operation.name"));
        Assert.Equal(_telemetry.Span("SaveChanges SqliteConnection").SpanId, span.ParentSpanId);
    }

    [Fact]
    public async Task FailedCommand_IsAnError()
    {
        // Arrange
        _database.Execute("INSERT INTO Customer (Id, Name) VALUES (1, 'Taken')");
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.GetRepository<ICustomerRepository>().AddAsync(new Customer(2, "Taken"), CancellationToken);

        // Act
        await Assert.ThrowsAsync<SqliteException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        var span = Assert.Single(SqlSpans());
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(SqliteException).FullName, span.GetTagItem("error.type"));
    }

    [Fact]
    public async Task CancelledCommand_IsNotAnError()
    {
        // Arrange: a first query opens the connection, so the cancellation reaches the command, inside its span.
        await using var provider = _database.BuildDapperProvider();
        await using var scope = provider.CreateAsyncScope();
        var customerReadRepository = scope.ServiceProvider.GetRequiredService<ICustomerReadRepository>();
        await customerReadRepository.CountAsync(CancellationToken);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => customerReadRepository.CountAsync(cancellation.Token));

        // Assert
        var spans = SqlSpans();
        Assert.Equal(2, spans.Count);
        Assert.Equal(ActivityStatusCode.Unset, spans[1].Status);
        Assert.Null(spans[1].GetTagItem("error.type"));
    }

    [Theory]
    [InlineData("SELECT Name FROM Customer WHERE Name = 'Ada'", "SELECT", "Customer", "SELECT Name FROM Customer WHERE Name = ?")]
    [InlineData("  \n insert INTO \"Order\" (Id, Total) VALUES (1, 4.5)", "INSERT", "Order", "  \n insert INTO \"Order\" (Id, Total) VALUES (?, ?)")]
    [InlineData("Update [dbo].[Customer] SET Name = N'O''Brien' WHERE Id = @id", "UPDATE", "dbo.Customer", "Update [dbo].[Customer] SET Name = ? WHERE Id = @id")]
    [InlineData("UPDATE OR REPLACE Customer SET Name = :name", "UPDATE", "Customer", "UPDATE OR REPLACE Customer SET Name = :name")]
    [InlineData("DELETE FROM `Customer` WHERE Id = $1", "DELETE", "Customer", "DELETE FROM `Customer` WHERE Id = $1")]
    [InlineData("-- by id\nSELECT * FROM Customer WHERE Id = 0x2A", "SELECT", "Customer", "\nSELECT * FROM Customer WHERE Id = ?")]
    [InlineData("SELECT /* 'Ada' */ * FROM Customer", "SELECT", "Customer", "SELECT  * FROM Customer")]
    [InlineData("SELECT EXTRACT(YEAR FROM CreatedAt) FROM Customer", "SELECT", "Customer", "SELECT EXTRACT(YEAR FROM CreatedAt) FROM Customer")]
    [InlineData("SELECT * FROM (SELECT Id FROM Customer) AS c JOIN Note ON 1 = 1", "SELECT", "Customer", "SELECT * FROM (SELECT Id FROM Customer) AS c JOIN Note ON ? = ?")]
    [InlineData("WITH c AS (SELECT 1) SELECT * FROM c", null, "c", "WITH c AS (SELECT ?) SELECT * FROM c")]
    [InlineData("SELECT $tag$it's$tag$, $$x$$, .5, 1e5", "SELECT", null, "SELECT ?, ?, ?, ?")]
    [InlineData("SELECT 'unclosed", "SELECT", null, "SELECT ?")]
    [InlineData("SELECTED", null, null, "SELECTED")]
    [InlineData("", null, null, "")]
    public void Parse_LeavesTheValuesOut(string sql, string? operation, string? collection, string queryText)
    {
        // Act
        var statement = SqlStatement.Parse(sql);

        // Assert
        Assert.Equal(operation, statement.Operation);
        Assert.Equal(collection, statement.Collection);
        Assert.Equal(queryText, statement.QueryText);
    }

    [Fact]
    public void Parse_NothingToLeaveOut_KeepsTheText()
    {
        // Arrange
        const string Sql = "SELECT * FROM Customer WHERE Id = @id";

        // Act & Assert: no copy.
        Assert.Same(Sql, SqlStatement.Parse(Sql).QueryText);
    }

    [Theory]
    [InlineData("SELECT * FROM Customer WHERE Name = 'it\\'s secret'", "Customer", "SELECT * FROM Customer WHERE Name = ?")]
    [InlineData("UPDATE Customer SET Name = 'a\\\\' WHERE Id = 2", "Customer", "UPDATE Customer SET Name = ? WHERE Id = ?")]
    [InlineData("SELECT * FROM Customer WHERE Name = \"Ada\"", "Customer", "SELECT * FROM Customer WHERE Name = ?")]
    [InlineData("SELECT * FROM Customer WHERE Name = \"say \\\"hi\\\"\"", "Customer", "SELECT * FROM Customer WHERE Name = ?")]
    [InlineData("SELECT * FROM `Customer` # by 'Ada' and secret\nWHERE Id = 1", "Customer", "SELECT * FROM `Customer` \nWHERE Id = ?")]
    [InlineData("SELECT * FROM Customer WHERE Name = N'it\\'s secret'", "Customer", "SELECT * FROM Customer WHERE Name = ?")]
    public void Parse_MySql_LeavesTheValuesOutOfItsSyntax(string sql, string collection, string queryText)
    {
        // Act
        var statement = SqlStatement.Parse(sql, "mysql");

        // Assert
        Assert.Equal(collection, statement.Collection);
        Assert.Equal(queryText, statement.QueryText);
    }

    [Theory]
    [InlineData("SELECT E'it\\'s secret' FROM Customer", "Customer", "SELECT ? FROM Customer")]
    [InlineData("SELECT 'C:\\' FROM Customer", "Customer", "SELECT ? FROM Customer")]
    [InlineData("SELECT \"Name\" FROM Customer", "Customer", "SELECT \"Name\" FROM Customer")]
    [InlineData("SELECT * FROM #Customer", "#Customer", "SELECT * FROM #Customer")]
    public void Parse_OtherDatabases_KeepStandardSyntax(string sql, string collection, string queryText)
    {
        // Act: a backslash escapes only in E'' strings, "Name" is a name, and #Customer a SQL Server temporary table.
        var statement = SqlStatement.Parse(sql, "postgresql");

        // Assert
        Assert.Equal(collection, statement.Collection);
        Assert.Equal(queryText, statement.QueryText);
    }

    [Theory]
    [InlineData("SELECT", "Customer", "main", "SELECT Customer")]
    [InlineData("SELECT", null, "main", "SELECT main")]
    [InlineData("SELECT", null, "", "SELECT")]
    [InlineData(null, "c", "main", "c")]
    [InlineData(null, null, "main", "main")]
    [InlineData(null, null, "", "sqlite")]
    public void SpanName_IsTheOperationAndTheTableOrDatabase(string? operation, string? collection, string database, string name) =>
        Assert.Equal(name, SqlTelemetry.SpanName(new SqlStatement(operation, collection, string.Empty), database, "sqlite"));

    [Fact]
    public void SystemNameOf_ProviderConnectionOrItsSubclass_NamesTheDatabase()
    {
        // Act & Assert
        Assert.Equal("sqlite", SqlTelemetry.SystemNameOf(typeof(SqliteConnection)));
        Assert.Equal("sqlite", SqlTelemetry.SystemNameOf(typeof(ReplicaConnection)));
        Assert.Equal("other_sql", SqlTelemetry.SystemNameOf(typeof(System.Data.Common.DbConnection)));
    }

    private List<Activity> SqlSpans() =>
        _telemetry.Activities.Where(static activity => activity.Source.Name == ArcanicRepositoryDiagnostics.SqlActivitySourceName).ToList();

    private sealed class ReplicaConnection(string connectionString) : SqliteConnection(connectionString);
}
