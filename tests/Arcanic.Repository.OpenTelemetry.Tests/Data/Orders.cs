using System.Diagnostics;
using System.Linq.Expressions;
using Arcanic.Repository.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Arcanic.Repository.OpenTelemetry.Tests.Data;

public sealed class Order : AggregateRoot<Guid>
{
    private Order()
    {
    }

    public Order(string number) : base(Guid.NewGuid())
    {
        Number = number;
    }

    public string Number { get; private set; } = string.Empty;
}

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Order>(order =>
        {
            order.HasKey(o => o.Id);
            // Unique: a second order with the same number makes the save fail.
            order.HasIndex(o => o.Number).IsUnique();
        });
}

public interface IOrderRepository : IRepository<Order, Guid>
{
    // Throws when no order has the number.
    Task<Order> GetByNumberAsync(string number, CancellationToken cancellationToken = default);

    // Returns a plain Task.
    Task WarmUpAsync(CancellationToken cancellationToken = default);
}

internal sealed class OrderRepository(OrdersDbContext dbContext)
    : EfCoreRepository<OrdersDbContext, Order, Guid>(dbContext), IOrderRepository
{
    public Task<Order> GetByNumberAsync(string number, CancellationToken cancellationToken = default) =>
        Set.SingleAsync(order => order.Number == number, cancellationToken);

    public async Task WarmUpAsync(CancellationToken cancellationToken = default) =>
        await Set.AnyAsync(cancellationToken);
}

public interface IOrderReadRepository : IReadRepository<Order, Guid>
{
    Task<List<string>> ListNumbersAsync(CancellationToken cancellationToken = default);

    // The span current while the repository runs, after an await: the parent of the database spans it causes.
    Task<string?> CurrentSpanNameAsync();

    // Returns a ValueTask.
    ValueTask<int> CountWithPrefixAsync(string prefix, CancellationToken cancellationToken = default);

    // A generic method.
    Task<List<TResult>> SelectAsync<TResult>(Expression<Func<Order, TResult>> selector, CancellationToken cancellationToken = default);
}

internal sealed class OrderReadRepository(OrdersDbContext dbContext)
    : EfCoreReadRepository<OrdersDbContext, Order, Guid>(dbContext), IOrderReadRepository
{
    public Task<List<string>> ListNumbersAsync(CancellationToken cancellationToken = default) =>
        Query.OrderBy(order => order.Number).Select(order => order.Number).ToListAsync(cancellationToken);

    public async Task<string?> CurrentSpanNameAsync()
    {
        await Task.Yield();
        return Activity.Current?.DisplayName;
    }

    public async ValueTask<int> CountWithPrefixAsync(string prefix, CancellationToken cancellationToken = default) =>
        await Query.CountAsync(order => order.Number.StartsWith(prefix), cancellationToken);

    public Task<List<TResult>> SelectAsync<TResult>(Expression<Func<Order, TResult>> selector, CancellationToken cancellationToken = default) =>
        Query.Select(selector).ToListAsync(cancellationToken);
}

public interface IOrderDapperReadRepository : IReadRepository<Order, Guid>
{
    Task<IReadOnlyList<string>> ListNumbersAsync(CancellationToken cancellationToken = default);
}

// A Dapper read repository next to EF Core: it reads through the DbContext's connection.
internal sealed class OrderDapperReadRepository(IDbSession session)
    : DapperReadRepository<Order, Guid>(session), IOrderDapperReadRepository
{
    // EF Core names the table after the entity, and ORDER is an SQL keyword.
    protected override string TableName => "\"Order\"";

    public Task<IReadOnlyList<string>> ListNumbersAsync(CancellationToken cancellationToken = default) =>
        QueryAsync<string>($"SELECT Number FROM {TableName} ORDER BY Number", cancellationToken: cancellationToken);
}
