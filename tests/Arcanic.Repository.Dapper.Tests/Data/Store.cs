using Arcanic.Repository.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Dapper.Tests.Data;

public sealed class Customer : AggregateRoot<int>
{
    // For Dapper and EF Core.
    private Customer()
    {
    }

    public Customer(int id, string name) : base(id)
    {
        Name = name;
    }

    public string Name { get; private set; } = string.Empty;

    public void Rename(string name) => Name = name;
}

public sealed class Note : AggregateRoot<int>
{
    private Note()
    {
    }

    public Note(int id, string text) : base(id)
    {
        Text = text;
    }

    public string Text { get; private set; } = string.Empty;
}

// The write side, on Dapper: every write is staged, and runs in IUnitOfWork.SaveChangesAsync.
public interface ICustomerRepository : IRepository<Customer, int>
{
    Task<Customer?> FindByNameAsync(string name, CancellationToken cancellationToken = default);
}

internal sealed class CustomerRepository(IDbSession session) : DapperRepository<Customer, int>(session), ICustomerRepository
{
    public override Task AddAsync(Customer aggregate, CancellationToken cancellationToken = default)
    {
        Stage("INSERT INTO Customer (Id, Name) VALUES (@Id, @Name)", aggregate);
        return Task.CompletedTask;
    }

    public override void Update(Customer aggregate) =>
        Stage("UPDATE Customer SET Name = @Name WHERE Id = @Id", aggregate);

    public Task<Customer?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
        QuerySingleOrDefaultAsync<Customer>("SELECT * FROM Customer WHERE Name = @name", new { name }, cancellationToken);
}

// The read side, on Dapper, through the unit of work's connection.
public interface ICustomerReadRepository : IReadRepository<Customer, int>
{
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken = default);
}

internal sealed class CustomerReadRepository(IDbSession session) : DapperReadRepository<Customer, int>(session), ICustomerReadRepository
{
    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken = default) =>
        QueryAsync<string>("SELECT Name FROM Customer ORDER BY Name", cancellationToken: cancellationToken);
}

// The read side, on Dapper, through a connection of its own (a read replica, in an application).
public interface IReplicaCustomerReadRepository : IReadRepository<Customer, int>;

internal sealed class ReplicaCustomerReadRepository([FromKeyedServices(SqliteDatabase.ReplicaKey)] SqliteConnection connection)
    : DapperReadRepository<Customer, int>(connection), IReplicaCustomerReadRepository;

// The write side of notes, on EF Core, for the tests that mix both.
public interface INoteRepository : IRepository<Note, int>;

internal sealed class NoteRepository(StoreDbContext dbContext) : EfCoreRepository<StoreDbContext, Note, int>(dbContext), INoteRepository;

public sealed class StoreDbContext(DbContextOptions<StoreDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(customer =>
        {
            customer.ToTable("Customer");
            customer.Property(c => c.Id).ValueGeneratedNever();
        });

        modelBuilder.Entity<Note>(note =>
        {
            note.ToTable("Note");
            note.Property(n => n.Id).ValueGeneratedNever();
        });
    }
}
