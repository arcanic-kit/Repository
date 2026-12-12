using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests.Data;

// A named in-memory SQLite database, shared by every connection to it, which lives as long as its first connection:
// one per test. The repositories' connections and the test's checks see the same data.
public sealed class SqliteDatabase : IDisposable
{
    public const string ReplicaKey = "replica";

    private readonly SqliteConnection _keepAlive;

    public SqliteDatabase()
    {
        ConnectionString = $"Data Source=dapper-tests-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keepAlive = new SqliteConnection(ConnectionString);
        _keepAlive.Open();

        Execute("""
            CREATE TABLE Customer (Id INTEGER NOT NULL PRIMARY KEY, Name TEXT NOT NULL UNIQUE);
            CREATE TABLE Note (Id INTEGER NOT NULL PRIMARY KEY, Text TEXT NOT NULL);
            """);
    }

    public string ConnectionString { get; }

    // An application on Dapper alone.
    public ServiceProvider BuildDapperProvider()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped(ReplicaKey, (_, _) => new SqliteConnection(ConnectionString));
        services.AddArcanicRepository()
            .UseDapper(_ => new SqliteConnection(ConnectionString))
            .AddRepository<CustomerRepository>()
            .AddRepository<CustomerReadRepository>()
            .AddRepository<ReplicaCustomerReadRepository>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    // An application on EF Core, with Dapper repositories next to its EF Core ones.
    public ServiceProvider BuildMixedProvider()
    {
        var services = new ServiceCollection();
        services.AddDbContext<StoreDbContext>(options => options.UseSqlite(ConnectionString));
        services.AddArcanicRepository()
            .UseEntityFrameworkCore<StoreDbContext>()
            .UseDapper()
            .AddRepository<NoteRepository>()
            .AddRepository<CustomerRepository>()
            .AddRepository<CustomerReadRepository>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    // An application on EF Core whose Dapper read repositories have a connection of their own, chosen before or after EF Core.
    public ServiceProvider BuildMixedProviderWithReadConnection(bool dapperFirst = false)
    {
        var services = new ServiceCollection();
        services.AddDbContext<StoreDbContext>(options => options.UseSqlite(ConnectionString));
        var builder = services.AddArcanicRepository();
        if (dapperFirst)
        {
            builder.UseDapper(_ => new SqliteConnection(ConnectionString)).UseEntityFrameworkCore<StoreDbContext>();
        }
        else
        {
            builder.UseEntityFrameworkCore<StoreDbContext>().UseDapper(_ => new SqliteConnection(ConnectionString));
        }

        builder
            .AddRepository<NoteRepository>()
            .AddRepository<CustomerRepository>()
            .AddRepository<CustomerReadRepository>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public void Execute(string sql)
    {
        using var command = _keepAlive.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public long Count(string table, string where = "1 = 1")
    {
        using var command = _keepAlive.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table} WHERE {where}";
        return (long)command.ExecuteScalar()!;
    }

    public void Dispose() => _keepAlive.Dispose();
}
