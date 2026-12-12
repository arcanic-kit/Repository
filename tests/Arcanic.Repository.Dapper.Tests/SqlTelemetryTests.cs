using System.Diagnostics;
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
        Assert.Equal("SELECT main", span.DisplayName);
        Assert.Equal(ActivityKind.Client, span.Kind);
        Assert.Equal(parent.SpanId, span.ParentSpanId);
        Assert.Equal("sqlite", span.GetTagItem("db.system.name"));
        Assert.Equal("main", span.GetTagItem("db.namespace"));
        Assert.Equal("SELECT", span.GetTagItem("db.operation.name"));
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
        Assert.Equal("INSERT main", span.DisplayName);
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

    [Theory]
    [InlineData("SELECT * FROM Customer", "SELECT")]
    [InlineData("  \n insert INTO Customer VALUES (1)", "INSERT")]
    [InlineData("Update Customer SET Name = 'Ada'", "UPDATE")]
    [InlineData("DELETE FROM Customer", "DELETE")]
    [InlineData("WITH c AS (SELECT 1) SELECT * FROM c", null)]
    [InlineData("SELECTED", null)]
    [InlineData("", null)]
    public void OperationOf_NamesSingleOperationsOnly(string sql, string? operation) =>
        Assert.Equal(operation, SqlTelemetry.OperationOf(sql));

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
