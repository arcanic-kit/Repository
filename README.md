<p align="center">
  <img src="https://raw.githubusercontent.com/arcanic-kit/Repository/main/assets/images/logo.png" alt="Arcanic Repository logo" width="140" />
</p>

<h1 align="center">Arcanic Repository</h1>

<p align="center">
  ✨ The repository and unit of work patterns for .NET aggregates —<br />
  with a dependency-free domain layer and an Entity Framework Core implementation.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/Arcanic.Repository.EntityFrameworkCore"><img src="https://img.shields.io/nuget/v/Arcanic.Repository.EntityFrameworkCore?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=8258E0" alt="NuGet version" /></a>
  <a href="https://www.nuget.org/packages/Arcanic.Repository.EntityFrameworkCore"><img src="https://img.shields.io/nuget/dt/Arcanic.Repository.EntityFrameworkCore?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=9B45D6" alt="NuGet downloads" /></a>
  <a href="https://github.com/arcanic-kit/Repository/actions/workflows/build-and-test.yml"><img src="https://img.shields.io/github/actions/workflow/status/arcanic-kit/Repository/build-and-test.yml?style=for-the-badge&logo=githubactions&logoColor=white&label=Build" alt="Build" /></a>
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10 | 11" /></a>
  <a href="https://github.com/arcanic-kit/Repository/blob/main/LICENSE"><img src="https://img.shields.io/github/license/arcanic-kit/Repository?style=for-the-badge&color=B026B5" alt="MIT license" /></a>
</p>

## 🌟 Features

- 🧱 **Domain building blocks**: `Entity<TId>` (identity equality) and `AggregateRoot<TId>`
- 📚 **A write side and a read side per aggregate**: `IRepository<TAggregate, TId>` for commands (tracked) and `IReadRepository<TAggregate, TId>` for queries (untracked), each extended with the queries the aggregate needs
- 🧾 **Unit of work**: application services inject `IUnitOfWork` alone, get their repositories from it, and save everything they staged in one transaction, or span several saves with `BeginTransactionAsync`, `CommitTransactionAsync` and `RollbackTransactionAsync`
- 🗄️ **Entity Framework Core**: derive from `EfCoreRepository<TDbContext, TAggregate, TId>` or `EfCoreReadRepository<TDbContext, TAggregate, TId>` and write only your queries
- 🗃️ **Dapper, alone or with EF Core**: `DapperRepository<TAggregate, TId>` and `DapperReadRepository<TAggregate, TId>`, for example reads on Dapper and writes on EF Core, over one connection and one transaction
- 🌱 **Safe updates of aggregates**: new child entities with keys your domain generated are inserted, not taken for existing rows
- 💉 **Dependency injection**: register every repository of an assembly in one call, as its class and each of its repository interfaces
- 🔭 **OpenTelemetry**: a span and a duration metric for every save and repository query, with one call
- 🪶 **A clean domain layer**: the abstractions package has no dependencies at all

## 📦 Installation

```bash
dotnet add package Arcanic.Repository.Abstractions         # in the domain project
dotnet add package Arcanic.Repository.EntityFrameworkCore  # in the infrastructure project, for EF Core
dotnet add package Arcanic.Repository.Dapper               # in the infrastructure project, for Dapper (alone or with EF Core)
dotnet add package Arcanic.Repository.Dapper.Sqlite        # instead of the one above, for Dapper on SQLite
dotnet add package Arcanic.Repository.OpenTelemetry        # tracing and metrics (optional)
```

| Package | What it holds | Depends on |
|---|---|---|
| `Arcanic.Repository.Abstractions` | `Entity<TId>`, `AggregateRoot<TId>`, `IRepository<TAggregate, TId>`, `IReadRepository<TAggregate, TId>`, `IUnitOfWork` (`GetRepository`, `SaveChangesAsync`, `BeginTransactionAsync`, `CommitTransactionAsync`, `RollbackTransactionAsync`) | nothing |
| `Arcanic.Repository` | registration, the unit of work, `IDbSession` (the unit of work's link to the database) | the abstractions, `Microsoft.Extensions.DependencyInjection.Abstractions` |
| `Arcanic.Repository.EntityFrameworkCore` | `EfCoreRepository<TDbContext, TAggregate, TId>`, `EfCoreReadRepository<TDbContext, TAggregate, TId>`, `UseEntityFrameworkCore<TDbContext>()` | `Arcanic.Repository`, `Microsoft.EntityFrameworkCore.Relational` |
| `Arcanic.Repository.Dapper` | `DapperRepository<TAggregate, TId>`, `DapperReadRepository<TAggregate, TId>`, `UseDapper(...)` and its `DapperConfiguration` | `Arcanic.Repository`, `Dapper` |
| `Arcanic.Repository.Dapper.Sqlite` | `UseDapperSqlite(connectionString)`, `AddSqliteTypeHandlers()`, `SqliteGuidTypeHandler` | `Arcanic.Repository.Dapper`, `Microsoft.Data.Sqlite` |
| `Arcanic.Repository.OpenTelemetry` | `AddTelemetry()`: tracing and metrics | `Arcanic.Repository`, `OpenTelemetry.Api.ProviderBuilderExtensions` |

The EF Core and Dapper packages bring `Arcanic.Repository` with them: you never add it yourself.

> 🎯 Targets **.NET 10** and **.NET 11**, with EF Core 10 and 11 respectively.
>
> 🔢 The major version follows .NET: **11.x** supports .NET 10 and 11.

The domain types (`Entity`, `AggregateRoot`, `IRepository`, `IReadRepository` and `IUnitOfWork`) are in the `Arcanic.Repository.Abstractions` namespace, so the domain needs only `using Arcanic.Repository.Abstractions;`. Every other public type is in `Arcanic.Repository`, so one `using Arcanic.Repository;` covers the other packages.

## 🚀 Quick start

### 1️⃣ Model the aggregate (domain)

```csharp
using Arcanic.Repository.Abstractions;

public sealed class Product : AggregateRoot<Guid>
{
    private readonly List<ProductReview> _reviews = [];

    private Product() { } // for EF Core

    private Product(Guid id, string name, decimal price) : base(id)
    {
        Name = name;
        Price = price;
    }

    public string Name { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public IReadOnlyCollection<ProductReview> Reviews => _reviews;

    public static Product Create(string name, decimal price) => new(Guid.NewGuid(), name, price);

    public void ChangePrice(decimal price) => Price = price;

    public void AddReview(int rating, string comment) => _reviews.Add(new ProductReview(Guid.NewGuid(), rating, comment));
}

public sealed class ProductReview : Entity<Guid> { /* ... */ }

// The write side, for commands: what it loads is tracked.
public interface IProductRepository : IRepository<Product, Guid>
{
    Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default);
}

// The read side, for queries: what it returns is untracked.
public interface IProductReadRepository : IReadRepository<Product, Guid>
{
    Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default);
}
```

### 2️⃣ Implement the repositories (infrastructure)

`GetByIdAsync`, `AddAsync`, `Update` and `Remove` come from `EfCoreRepository`, and `GetByIdAsync`, `ExistsAsync` and `CountAsync` from `EfCoreReadRepository`. Write only the aggregate's own queries: against `Set` or `DbContext` on the write side, against `Query` (untracked) on the read side:

```csharp
using Arcanic.Repository;
using Microsoft.EntityFrameworkCore;

internal sealed class ProductRepository(AppDbContext dbContext)
    : EfCoreRepository<AppDbContext, Product, Guid>(dbContext), IProductRepository
{
    public Task<Product?> GetWithReviewsAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set.Include(product => product.Reviews).FirstOrDefaultAsync(product => product.Id == id, cancellationToken);
}

internal sealed class ProductReadRepository(AppDbContext dbContext)
    : EfCoreReadRepository<AppDbContext, Product, Guid>(dbContext), IProductReadRepository
{
    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken cancellationToken = default) =>
        await Query.OrderBy(product => product.Name).ToListAsync(cancellationToken);
}
```

### 3️⃣ Register

```csharp
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

builder.Services
    .AddArcanicRepository()                                  // IUnitOfWork
    .UseEntityFrameworkCore<AppDbContext>()                  // saves through AppDbContext (or .UseDapper(...), see Dapper)
    .AddRepositoriesFromAssemblyContaining<AppDbContext>();  // ProductRepository and ProductReadRepository, as their interfaces
```

Your application registers the `DbContext` itself (`AddDbContext`, Aspire's `AddNpgsqlDbContext`…); Arcanic.Repository adds the unit of work and the repositories on top of it.

### 4️⃣ Use it (application)

The application layer injects the unit of work only, and gets the repositories it needs from it:

```csharp
public sealed class AddProductReviewHandler(IUnitOfWork unitOfWork)
{
    public async Task<bool> HandleAsync(Guid productId, int rating, string comment, CancellationToken cancellationToken)
    {
        var productRepository = unitOfWork.GetRepository<IProductRepository>();
        var product = await productRepository.GetWithReviewsAsync(productId, cancellationToken);

        if (product is null)
        {
            return false;
        }

        product.AddReview(rating, comment);

        productRepository.Update(product);                    // stages the new review as an insert
        await unitOfWork.SaveChangesAsync(cancellationToken); // saves everything the scope staged, in one transaction

        return true;
    }
}
```

Queries take the read repository from the unit of work the same way:

```csharp
public sealed class ListProductsHandler(IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<ProductDto>> HandleAsync(CancellationToken cancellationToken)
    {
        var productReadRepository = unitOfWork.GetRepository<IProductReadRepository>();
        var products = await productReadRepository.ListAsync(cancellationToken);

        return [.. products.Select(ProductDto.From)];
    }
}
```

## 🧾 How saving works

A repository never saves. `AddAsync`, `Update` and `Remove` stage changes in the scope's `DbContext` (or, for a Dapper repository, in the scope's queue of SQL writes). `IUnitOfWork.SaveChangesAsync` writes them all at once, in one transaction, so one operation can change several aggregates consistently:

```csharp
var orderRepository = unitOfWork.GetRepository<IOrderRepository>();
var customerRepository = unitOfWork.GetRepository<ICustomerRepository>();

await orderRepository.AddAsync(order, cancellationToken);
customer.RecordOrder(order.Id);
customerRepository.Update(customer);

await unitOfWork.SaveChangesAsync(cancellationToken); // both, or neither
```

`GetRepository<TRepository>()` takes any repository interface, write or read: your own (`IProductRepository`, `IProductReadRepository`) or the generic ones (`IRepository<Product, Guid>`, `IReadRepository<Product, Guid>`). It returns the scope's instance, the same one constructor injection would give, so the repositories and the unit of work share the scope's `DbContext`. It throws an `InvalidOperationException` when no repository is registered for the interface. Injecting repositories directly still works, for code that prefers it.

The repositories and the unit of work are scoped (one per request in ASP.NET Core), as the `DbContext` is.

### Transactions

Each save runs in a transaction of its own. When an operation needs several saves to commit together (a save that generates a key a later step needs, say), or wants to decide after saving whether to keep what it wrote, open a transaction on the unit of work:

```csharp
await unitOfWork.BeginTransactionAsync(cancellationToken);

try
{
    await orderRepository.AddAsync(order, cancellationToken);
    await unitOfWork.SaveChangesAsync(cancellationToken); // in the transaction, not committed yet

    invoice.Bill(order.Id);
    await invoiceRepository.AddAsync(invoice, cancellationToken);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    await unitOfWork.CommitTransactionAsync(cancellationToken); // both saves, or neither
}
catch
{
    await unitOfWork.RollbackTransactionAsync(cancellationToken);
    throw;
}
```

- Between `BeginTransactionAsync` and `CommitTransactionAsync`, every save runs in that transaction, EF Core changes and Dapper writes alike, and so do the queries on the session's connection: they see what the transaction wrote. Dapper read repositories with a connection of their own (`UseDapper(connectionFactory)` next to EF Core) stay outside it.
- `CommitTransactionAsync` commits only what was saved: call `SaveChangesAsync` first. If the commit fails, the transaction stays open for `RollbackTransactionAsync`.
- `RollbackTransactionAsync` undoes every save since `BeginTransactionAsync` and discards what's staged and not yet saved. On EF Core it also clears the change tracker, whose entries would otherwise claim rows that no longer exist: read aggregates again before changing them.
- A scope that ends with the transaction still open rolls it back.
- `HasActiveTransaction` tells whether one is open, which a pipeline behavior can check before opening its own. On EF Core it also sees a transaction begun on the `DbContext` (`Database.BeginTransactionAsync()`), which `CommitTransactionAsync` and `RollbackTransactionAsync` then end.
- One transaction at a time: `BeginTransactionAsync` throws an `InvalidOperationException` while one is open, and `CommitTransactionAsync` and `RollbackTransactionAsync` throw when none is.

## 🔄 Reading and updating

Each aggregate has two sides, and a command or a query picks the one it needs:

| | Write side: `IRepository<TAggregate, TId>` | Read side: `IReadRepository<TAggregate, TId>` |
|---|---|---|
| Used by | commands, which change the aggregate | queries, which only read it |
| Tracked | ✅ changes to what it loads are saved | ❌ no change-tracking snapshot, nothing saved |
| Built-in members | `GetByIdAsync`, `AddAsync`, `Update`, `Remove` | `GetByIdAsync`, `ExistsAsync`, `CountAsync` |
| EF Core base class | `EfCoreRepository` (`Set`, `DbContext`) | `EfCoreReadRepository` (`Query`, `DbContext`) |

Both `GetByIdAsync` load the root only. Override them, or add a query like `GetWithReviewsAsync`, to include child collections. To change a root, load it through the write side: changing what the read side returned saves nothing.

**Call `Update` after changing an aggregate.** For a **tracked** root, `Update` finds the entities newly added anywhere in the aggregate (its collections, their collections…) and stages them as new; changes to the entities already tracked are picked up by `SaveChangesAsync`. This matters when your domain generates keys, as `Guid.NewGuid()` does: EF Core takes an untracked entity whose key is already set for an existing row, and would send an `UPDATE` for a row that was never inserted. `Update` adds those entities first, so they're inserted.

For a **detached** root (read through the read side, or built from a request), `Update` attaches the whole graph as modified. Load the root tracked when the operation adds entities to it.

Entities removed from a collection are deleted when the relationship is required: configure an aggregate's children with `IsRequired()` (a shadow foreign key is optional by default) and `OnDelete(DeleteBehavior.Cascade)`.

Every member of `EfCoreRepository` and `EfCoreReadRepository` is virtual, so a repository can change any of this for its aggregate.

## 💉 Registration

```csharp
services
    .AddArcanicRepository(configuration =>
    {
        configuration.RepositoryLifetime = ServiceLifetime.Scoped; // default; Transient also works, Singleton is rejected
        configuration.IncludeInternalTypes = true;                // default: repositories are usually internal
    })
    .UseEntityFrameworkCore<AppDbContext>()                       // or .UseDapper(_ => new NpgsqlConnection(connectionString))
    .AddRepositoriesFromAssembly(typeof(AppDbContext).Assembly)  // or AddRepositoriesFromAssemblies / AddRepositoriesFromAssemblyContaining<T>
    .AddRepository<LegacyOrderRepository>();                      // or one at a time
```

- Each repository is registered as its own class and as every interface it implements that is, or extends, `IRepository<TAggregate, TId>` or `IReadRepository<TAggregate, TId>`. The interfaces resolve the class, so they share one instance per scope.
- Registering a repository twice has no effect, and the first repository registered for an interface keeps it.
- One `IUnitOfWork` is registered per application, and it saves through the technology the builder chooses: `UseEntityFrameworkCore<AppDbContext>()` (from `Arcanic.Repository.EntityFrameworkCore`) or `UseDapper(connectionFactory)` (from `Arcanic.Repository.Dapper`). `AddArcanicRepository<AppDbContext>()` is a shortcut for `AddArcanicRepository().UseEntityFrameworkCore<AppDbContext>()`. Choosing the same session twice has no effect; choosing a different one throws an `InvalidOperationException`. To mix EF Core and Dapper, chain `UseEntityFrameworkCore<AppDbContext>()` with `UseDapper(connectionFactory)` (Dapper reads on its own connection) or `UseDapper()` (Dapper shares EF Core's connection): see [Dapper and EF Core together](#dapper-and-ef-core-together).

> ⚠️ Assembly scanning uses reflection, so it isn't trimming or Native AOT safe: the scanning methods carry `[RequiresUnreferencedCode]`. `AddRepository<T>` is annotated for the trimmer.

## 🗃️ Dapper

`Arcanic.Repository.Dapper` puts repositories on [Dapper](https://github.com/DapperLib/Dapper): your SQL, mapped to your aggregates. Use it alone, or next to EF Core for the queries where you want to write the SQL yourself.

### Dapper only

```csharp
services
    .AddArcanicRepository()
    .UseDapper(_ => new NpgsqlConnection(connectionString)) // one connection per scope, opened on first use, disposed with the scope
    .AddRepositoriesFromAssemblyContaining<CustomerRepository>();
```

```csharp
internal sealed class CustomerReadRepository(IDbSession session)
    : DapperReadRepository<Customer, Guid>(session), ICustomerReadRepository
{
    public Task<IReadOnlyList<Customer>> ListAsync(CancellationToken cancellationToken = default) =>
        QueryAsync<Customer>("SELECT * FROM Customer ORDER BY Name", cancellationToken: cancellationToken);
}

internal sealed class CustomerRepository(IDbSession session)
    : DapperRepository<Customer, Guid>(session), ICustomerRepository
{
    public override Task AddAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        Stage("INSERT INTO Customer (Id, Name) VALUES (@Id, @Name)", customer);
        return Task.CompletedTask;
    }

    public override void Update(Customer customer) =>
        Stage("UPDATE Customer SET Name = @Name WHERE Id = @Id", customer);
}
```

- 📖 **Built in:** `GetByIdAsync` (`SELECT * FROM {TableName} WHERE {IdColumn} = @id`), `ExistsAsync`, `CountAsync`, and `Remove` (a `DELETE` by id). `TableName` defaults to the aggregate's class name and `IdColumn` to `Id`: override them, or the methods, to fit your schema. Everything is virtual.
- ✍️ **Yours to write:** `AddAsync` and `Update`, since only you know the statements for the root and its children. Write your own queries with `QueryAsync`, `QuerySingleOrDefaultAsync` and `ExecuteScalarAsync`, which run on the session's connection and transaction, or reach Dapper directly through `GetConnectionAsync()` and `Transaction`.
- 🧾 **Writes are staged, like EF Core's:** `Stage` sends nothing. `IUnitOfWork.SaveChangesAsync` runs the staged statements in order, in one transaction, and returns the rows they changed. If one fails, they're all rolled back. A scope that ends without a save writes nothing.

### Dapper and EF Core together

Choose EF Core as the session, then add Dapper next to it. A common split is Dapper on the read side, for hand-tuned queries, and EF Core on the write side, for change tracking. Dapper either gets a connection of its own, from your connection string, or shares the `DbContext`'s:

```csharp
// Dapper on a connection of its own: no DbContext involved in the reads (the sample)
services
    .AddArcanicRepository()
    .UseEntityFrameworkCore<AppDbContext>()                         // the unit of work saves through AppDbContext
    .UseDapper(_ => new NpgsqlConnection(connectionString))         // the Dapper read repositories read on their own connection
    .AddRepositoriesFromAssemblyContaining<AppDbContext>();

// Dapper on the DbContext's connection
services
    .AddArcanicRepository()
    .UseEntityFrameworkCore<AppDbContext>()
    .UseDapper()                                                    // the Dapper repositories run on AppDbContext's connection
    .AddRepositoriesFromAssemblyContaining<AppDbContext>();
```

| | Own connection: `UseDapper(connectionFactory)` | Shared: `UseDapper()` |
|---|---|---|
| Dapper read repositories | read on their own connection, created and opened on first use, disposed with the scope | read on the `DbContext`'s connection |
| Transaction | none: they see what is committed | the `DbContext`'s current one: they also see what it hasn't committed yet |
| Dapper write repositories | on the `DbContext`'s connection | on the `DbContext`'s connection |

Either way the unit of work saves through the `DbContext`, and the order of `UseEntityFrameworkCore` and `UseDapper` doesn't matter. Dapper write repositories always run on the `DbContext`'s connection, because that's what lets their writes commit with its changes: `SaveChangesAsync` then opens a transaction, saves the EF Core changes, runs the staged Dapper statements, and commits: both, or neither. If you opened a transaction yourself (`Database.BeginTransactionAsync()`), it runs inside yours and leaves the commit to you.

### A read repository on its own connection

`DapperReadRepository` also has a `DbConnection` constructor, for a read replica or another database. The application registers the connection, opened on first use and outside any transaction:

```csharp
services.AddKeyedScoped("replica", (_, _) => new NpgsqlConnection(replicaConnectionString));

internal sealed class ReportReadRepository([FromKeyedServices("replica")] NpgsqlConnection connection)
    : DapperReadRepository<Order, Guid>(connection), IReportReadRepository
{
    // ...
}
```

### Good to know

- 🔍 **No change tracking:** what `Update` writes is what its SQL says. Load, change and save the whole aggregate yourself.
- 🧬 **Types are your database's:** Dapper maps columns through your ADO.NET provider. When the database stores a type in its own format, register a Dapper type handler in either `UseDapper`: `UseDapper(dapper => dapper.AddTypeHandler(new MoneyTypeHandler()))`, or `UseDapper(connectionFactory, dapper => ...)`. `AddTypeHandler` also removes Dapper's built-in mapping of the type, without which Dapper would never ask the handler for a `Guid`, a `DateTime` or a `decimal`. Dapper's handlers are process-wide.
- ⚠️ **No Native AOT:** Dapper maps rows with runtime code generation, so a Dapper repository isn't trimming or Native AOT safe.

### SQLite

`Arcanic.Repository.Dapper.Sqlite` adds SQLite to the Dapper package, which it brings along:

```csharp
// Dapper alone: a SqliteConnection per scope, and the SQLite type handlers
services.AddArcanicRepository()
    .UseDapperSqlite("Data Source=app.db")
    .AddRepositoriesFromAssemblyContaining<CustomerRepository>();

// Dapper next to EF Core on SQLite, reading on its own connection (the sample)
services.AddArcanicRepository()
    .UseEntityFrameworkCore<AppDbContext>()
    .UseDapperSqlite(connectionString)
    .AddRepositoriesFromAssemblyContaining<AppDbContext>();

// Dapper next to EF Core on SQLite, on the DbContext's connection
services.AddArcanicRepository()
    .UseEntityFrameworkCore<AppDbContext>()
    .UseDapper(dapper => dapper.AddSqliteTypeHandlers())
    .AddRepositoriesFromAssemblyContaining<AppDbContext>();
```

The type handlers read and write values as EF Core stores them on SQLite. EF Core stores a `Guid` as uppercase `TEXT`, while Microsoft.Data.Sqlite sends a `Guid` parameter as a `BLOB`, so without `SqliteGuidTypeHandler` a Dapper query by a `Guid` key finds nothing. Other databases have a native `Guid` type and need nothing.

## 🔭 OpenTelemetry

Trace every save of the unit of work and every repository call, and measure how long they take:

```csharp
services.AddArcanicRepository()
    .UseEntityFrameworkCore<AppDbContext>()
    .AddRepositoriesFromAssemblyContaining<AppDbContext>()
    .AddTelemetry(); // 🔭 that's all the repositories need (package Arcanic.Repository.OpenTelemetry, referenced by this project)
```

`AddTelemetry()` plugs the repositories into your app's OpenTelemetry setup. Your app still chooses where telemetry goes:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation())
    .UseOtlpExporter(); // Aspire dashboard, Jaeger, Grafana, ...
```

A request then reads as one trace. With [Arcanic.Mediator](https://github.com/arcanic-kit/Mediator)'s own `AddTelemetry()`, the repository spans nest under the handler:

```
POST /products
└─ Send CreateProductCommand
   └─ Handle CreateProductCommandHandler
      ├─ NameExists ProductRepository
      └─ SaveChanges AppDbContext
```

Your repositories need nothing for it: every asynchronous method of a repository (any class implementing `IRepository<TAggregate, TId>` or `IReadRepository<TAggregate, TId>`: EF Core, Dapper or your own), the built-in reads and your own queries alike, gets a span named after the method (without its `Async` suffix) and the repository. `ListAsync` of `ProductReadRepository` becomes `List ProductReadRepository`.

| Span | Attributes |
|------|------------|
| `SaveChanges {Context}`: `IUnitOfWork.SaveChangesAsync`, named after the `DbContext` (or, with Dapper only, the connection type) | `arcanic.repository.context.type`, `arcanic.repository.save.entries_written` |
| `{Operation} {Repository}`: every asynchronous repository method, returning a `Task` or a `ValueTask` | `arcanic.repository.operation`, `arcanic.repository.kind` (`Write` or `Read`), `arcanic.repository.type`, `arcanic.repository.aggregate.type` |
| `{db.operation.name} {table}` (`SELECT Product`, or the database when no table is found): every SQL command of a Dapper repository, a client span | `db.system.name`, `db.namespace`, `db.operation.name`, `db.collection.name` (the first table the SQL names), `db.query.text` (the SQL without its values: literals become `?`, comments are dropped, parameters stay as `@name`) |

The SQL spans nest under the repository's, or under `SaveChanges` for staged writes:

```
GET /products
└─ Send ListProductsQuery
   └─ Handle ListProductsQueryHandler
      └─ List ProductReadRepository
         ├─ SELECT Product
         └─ SELECT ProductReview
```

🗄️ **The SQL:** the Dapper repositories trace the commands of their helpers (`QueryAsync`, `QuerySingleOrDefaultAsync`, `ExecuteScalarAsync`), of the built-in reads and of `Stage`, on the `Arcanic.Repository.Sql` source, following OpenTelemetry's database semantic conventions; commands you run yourself on `GetConnectionAsync()` aren't. EF Core's SQL comes from EF Core's own instrumentation, which your app adds (the sample uses `AddEntityFrameworkCoreInstrumentation()`). Most database drivers don't trace their commands (Microsoft.Data.Sqlite doesn't). If yours does, such as SqlClient's `AddSqlClientInstrumentation()` or Npgsql's `AddNpgsql()`, set `AddTelemetry(o => o.EnableSqlTracing = false)` to avoid two spans per command.

> 💡 By default, EF Core's instrumentation names every SQL span after the database (`main`) and keeps the SQL in `db.statement`. Set the environment variable `OTEL_SEMCONV_STABILITY_OPT_IN=database` (the sample's AppHost does) and its spans are named after the statement (`INSERT`, `UPDATE`, `DELETE`, `SELECT`), with the SQL in `db.query.text`, like the Dapper spans. The instrumentation reads the environment variable only, not `appsettings.json`.

`AddAsync`, `Update` and `Remove` only stage changes in memory, so they aren't traced: the save is where the database is reached. When something throws, the span gets an `Error` status, an `error.type` attribute and the exception (type, message and stack trace) as a span event. A cancellation through the operation's own token isn't counted as an error, on the span or in the metrics.

How it works: `Arcanic.Repository.OpenTelemetry` ships a source generator. At compile time, it writes a decorator for each repository interface (`IProductReadRepository`, `IRepository<Product, Guid>`, ...) of your repositories, which runs each call inside its span and forwards it to the scope's repository. Resolving the interface returns the decorator. No reflection and no runtime code generation, so it works with trimming and Native AOT (Dapper itself doesn't). So:

- 📍 Reference `Arcanic.Repository.OpenTelemetry` in the project that holds the repositories (your infrastructure layer): the generator runs there, and only there.
- 🔌 Get repositories through their interfaces, by injection or `IUnitOfWork.GetRepository<T>()`. A repository resolved by its class, or one that calls its own methods, skips the decorator, so those calls aren't traced.
- 🧩 Traced: methods returning a `Task` or a `ValueTask`, generic ones included. Not traced: synchronous methods, and methods with `ref`, `out` or `in` parameters, which can't be awaited inside a span.

📊 Two histograms (seconds), with the attributes of their spans (but not `entries_written`) and, on failure, `error.type`:

- `arcanic.repository.save.duration`: every `SaveChangesAsync`
- `arcanic.repository.operation.duration`: every traced repository method

> 💡 `AddTelemetry(o => o.EnableMetrics = false)` keeps tracing only (or `EnableTracing = false` for metrics only). Not using `Arcanic.Repository.OpenTelemetry`? Subscribe directly with `AddSource("Arcanic.Repository", "Arcanic.Repository.Sql")` and `AddMeter("Arcanic.Repository")`: you get the saves and the Dapper SQL, but no repository method spans, since those come from the package's generator.
>
> 🔒 Database exception messages can contain the values being written, such as the duplicate key of a unique index. `AddTelemetry(o => o.RecordExceptionMessages = false)` keeps them out of your telemetry backend; failed spans still get the status, `error.type`, and the types and stack traces of the exception and its inner exceptions.
>
> ⚡ With no listener attached, nothing creates a span, and a save allocates nothing extra. A repository call goes through its decorator, which checks a flag and forwards it: one interface call more, and one small decorator per interface resolved in a scope.

## 🧪 Sample

[`samples/CleanArchitecture`](samples/CleanArchitecture) is a Web API with a domain, an application layer on [Arcanic.Mediator](https://github.com/arcanic-kit/Mediator), and an infrastructure layer on SQLite, with the writes on EF Core and the reads on Dapper:

```bash
dotnet run --project samples/CleanArchitecture/CleanArchitecture.WebApi
# OpenAPI UI at http://localhost:5190/scalar/v1, requests in CleanArchitecture.WebApi.http
```

🔭 To see the traces and metrics, start it through [Aspire](https://aspire.dev) instead. The app host launches the API and opens the Aspire dashboard, where each request shows its mediator, repository and SQL spans:

```bash
dotnet run --project samples/CleanArchitecture/CleanArchitecture.AppHost
```

## 🧰 The Arcanic kit

- [Arcanic.Result](https://github.com/arcanic-kit/Result): the result pattern
- [Arcanic.Mediator](https://github.com/arcanic-kit/Mediator): commands, queries and events
- [Arcanic.FluentValidation](https://github.com/arcanic-kit/FluentValidation): validation rules
- [Arcanic.Endpoints](https://github.com/arcanic-kit/Endpoints): the REPR pattern for Minimal APIs

## 📄 License

MIT. See [LICENSE](LICENSE).
