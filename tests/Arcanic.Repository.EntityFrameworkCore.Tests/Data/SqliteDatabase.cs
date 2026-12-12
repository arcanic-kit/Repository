using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Tests.Data;

// An in-memory SQLite database that lives as long as its open connection: one per test.
public sealed class SqliteDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        Options = new DbContextOptionsBuilder<ShopDbContext>().UseSqlite(_connection).Options;

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public DbContextOptions<ShopDbContext> Options { get; }

    public ShopDbContext CreateContext() => new(Options);

    // A service collection with the context registered on this database, as an application would.
    public IServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ShopDbContext>(options => options.UseSqlite(_connection));
        return services;
    }

    public void Dispose() => _connection.Dispose();
}
