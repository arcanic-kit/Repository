# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```bash
# Restore dependencies
dotnet restore Arcanic.Repository.slnx

# Build
dotnet build Arcanic.Repository.slnx --configuration Release --no-restore

# Tests use xunit.v3 on Microsoft Testing Platform (opted in via global.json), so
# dotnet test takes --solution/--project and MTP options, not VSTest ones (--filter, --collect).

# Run all tests (both target frameworks; the EF Core and Dapper tests run on SQLite in memory, no Docker)
dotnet test --solution Arcanic.Repository.slnx --configuration Release --no-build

# Run tests with coverage (coverlet.MTP, Cobertura output)
dotnet test --solution Arcanic.Repository.slnx --configuration Release --no-build --results-directory ./coverage --coverlet --coverlet-output-format cobertura

# Run a single test class (xunit filters: --filter-class, --filter-method, --filter-trait)
dotnet test --project tests/Arcanic.Repository.EntityFrameworkCore.Tests --filter-class "Arcanic.Repository.EntityFrameworkCore.Tests.RepositoryTests"

# Pack NuGet packages (only src/ projects are packable)
dotnet pack Arcanic.Repository.slnx --configuration Release --no-build --output ./packages

# Run the sample (OpenAPI UI at http://localhost:5190/scalar/v1, SQLite file products.db, created on startup)
dotnet run --project samples/CleanArchitecture/CleanArchitecture.WebApi

# Run the sample through Aspire, with its traces and metrics in the Aspire dashboard
# (`aspire otel spans`, with the Aspire CLI, lists the spans the dashboard received)
dotnet run --project samples/CleanArchitecture/CleanArchitecture.AppHost
```

## What this is

The repository and unit of work patterns for aggregate roots, packaged like the other Arcanic kit libraries. It was extracted from the IronVolt API's `IBaseRepository`/`BaseRepository`, with one change: repositories stage changes and `IUnitOfWork` saves them, instead of saving on every call.

## Packages (`src/`)

- **`Arcanic.Repository.Abstractions`**: `Entity<TId>` (equal when same type and same `Id`), `AggregateRoot<TId>`, `IRepository<TAggregate, TId>` (the write side, for commands: `GetByIdAsync` tracked, `AddAsync`, `Update`, `Remove`, all staging only), `IReadRepository<TAggregate, TId>` (the read side, for queries, untracked: `GetByIdAsync`, `ExistsAsync`, `CountAsync`) and `IUnitOfWork` (`GetRepository<TRepository>()`, `SaveChangesAsync`). The two sides are separate interfaces (CQRS style), neither extends the other. Both extend the non-generic marker `IRepository`, which only exists to constrain `GetRepository` to repository types; it's never registered as a service. No dependencies at all: the domain layer references it. `RootNamespace` is `Arcanic.Repository`
- **`Arcanic.Repository`** (the core, no persistence technology): the registration (non-generic `AddArcanicRepository()`, `IArcanicRepositoryBuilder`, `DefaultArcanicRepositoryBuilder`, `Configuration/ArcanicRepositoryConfiguration`, `ArcanicRepositoryBuilderExtensions` with `UseDbSession<TSession>()`), `IDbSession`, and in `Internal/` the `UnitOfWork`, the assembly scanner, `RepositoryInterfaces` and `DbSessionRegistration`. Its telemetry lives in `Diagnostics/` (see below). Depends on the abstractions, plus `Microsoft.Extensions.DependencyInjection.Abstractions` on net10.0 only (in the shared framework from .NET 11). `InternalsVisibleTo` the technology packages, OpenTelemetry and their tests
- **`Arcanic.Repository.EntityFrameworkCore`**: `EfCoreRepository<TDbContext, TAggregate, TId>` (abstract, every member virtual, `protected DbContext` and `Set`), `EfCoreReadRepository<TDbContext, TAggregate, TId>` (abstract, every member virtual, `protected DbContext` and `Query`, an `AsNoTracking()` set that starts every query), `UseEntityFrameworkCore<TDbContext>()`, the shortcut `AddArcanicRepository<TDbContext>()` (= `AddArcanicRepository().UseEntityFrameworkCore<TDbContext>()`) and `Internal/EfCoreDbSession<TDbContext>`. Depends on the core and `Microsoft.EntityFrameworkCore.Relational` (per target framework release line; relational for `GetDbConnection`/`GetDbTransaction`)
- **`Arcanic.Repository.Dapper`**: `DapperReadRepository<TAggregate, TId>` (constructors `(IDbSession)` and `(DbConnection)`, the latter for a dedicated connection such as a read replica), `DapperRepository<TAggregate, TId>` (`(IDbSession)` only; `AddAsync`/`Update` abstract, `Remove` stages a `DELETE`, protected `Stage(sql, parameters)`), their shared `DapperRepositoryBase` (virtual `TableName`/`IdColumn`, `QueryAsync`/`QuerySingleOrDefaultAsync`/`ExecuteScalarAsync` on the session's connection and transaction; constructors `private protected`), `UseDapper<TConnection>(factory, configure?)` (Dapper as the session), `UseDapper(configure?)` (Dapper next to the session another call chose, e.g. after `UseEntityFrameworkCore`: registers nothing, only applies the configuration), `Configuration/DapperConfiguration` (`AddTypeHandler<T>`, which removes Dapper's built-in type map for `T` first, applied process-wide when `UseDapper` runs; void so a lambda never binds to the `Func` overload) and `Internal/DapperDbSession<TConnection>`. Depends on the core and `Dapper`. Dapper isn't AOT compatible (runtime code generation)
- **`Arcanic.Repository.Dapper.Sqlite`**: `UseDapperSqlite(connectionString, configure?)` (= `UseDapper(_ => new SqliteConnection(...), dapper => dapper.AddSqliteTypeHandlers())`, then `configure`), `AddSqliteTypeHandlers()` on `DapperConfiguration` (void, like `AddTypeHandler`) and `SqliteGuidTypeHandler` (a `Guid` as EF Core stores it on SQLite: uppercase TEXT; reads text in any case or a 16-byte BLOB). Public API only, no internals. Depends on the Dapper package and `Microsoft.Data.Sqlite` (per target framework release line). Its tests live in `Arcanic.Repository.Dapper.Tests`, which already runs on SQLite
- **`Arcanic.Repository.OpenTelemetry`**: `AddTelemetry(Action<ArcanicRepositoryTelemetryOptions>?)` on the repository builder, which subscribes the source and meter to the app's providers (`ConfigureOpenTelemetryTracerProvider`/`ConfigureOpenTelemetryMeterProvider`) and sets `RepositoryTelemetry.RecordExceptionMessages`, plus the source generator that writes the tracing decorators (packed as an analyzer, see Telemetry). Depends on `OpenTelemetry.Api.ProviderBuilderExtensions` only, and on exactly the same version of the core package (`ExactProjectReferenceVersions`, `src/Directory.Build.targets`), because it uses its internals and the generated code calls its instrumentation API. It doesn't depend on EF Core or Dapper

Public types of all packages live in the `Arcanic.Repository` namespace (configuration in `Arcanic.Repository.Configuration`, telemetry names in `Arcanic.Repository.Diagnostics`), internals in `Arcanic.Repository.Internal`, `Arcanic.Repository.EntityFrameworkCore.Internal`, `Arcanic.Repository.Dapper.Internal` and `Arcanic.Repository.Diagnostics`; the generated code in `Arcanic.Repository.Generated` (in the user's assembly). Never name a type `Repository`: it would clash with the namespace.

## Sessions: EF Core, Dapper, or both

- `IDbSession` is the unit of work's link to the database: `ContextType` (names the save span), `GetOpenConnectionAsync`, `CurrentTransaction`, `Stage(write)` and `SaveChangesAsync`. One session per application. `Internal/DbSessionRegistration` (a singleton instance in the service collection) records the session and an optional read connection, and resolves the scoped `IDbSession` from them; each session is registered as its own type. The same session type twice is a no-op, a different one throws, except a fallback session (`UseFallbackDbSession`, internal: Dapper's own connection), which any other session replaces, in either order. `GetOpenReadConnectionAsync`/`ReadTransaction` (default interface members: the session's connection and transaction) serve the read repositories. With a read connection next to a non-fallback session (`UseReadConnection`, internal), `IDbSession` resolves `Internal/ReadConnectionDbSession`, which forwards everything to the session but the reads: its own connection, lazily opened, disposed with the scope, no transaction. The Dapper package calls both internal methods, so it depends on the exact core version (`ExactProjectReferenceVersions`). `UnitOfWork` resolves the session lazily on the first save, so `GetRepository` works without one; a save without one throws, naming `UseEntityFrameworkCore`/`UseDapper`
- Dapper writes are staged closures (`Func<DbConnection, DbTransaction, CancellationToken, Task<int>>`), never run before `SaveChangesAsync`
- `DapperDbSession`: creates and opens its connection lazily, disposes it with the scope. A save with nothing staged returns 0; otherwise it begins a transaction (`CurrentTransaction` is set only during the save), runs the writes in order, commits; on failure the transaction is rolled back and the staged writes are already cleared
- `EfCoreDbSession`: with nothing staged, it's `DbContext.SaveChangesAsync` as before (non-relational providers still work). With staged writes: open the DbContext's connection, begin a transaction unless one is current, EF `SaveChangesAsync` first, then the Dapper writes (row counts summed), commit only the transaction it began. A caller's transaction stays the caller's to commit
- Mixing: `UseEntityFrameworkCore<TDbContext>()` plus `UseDapper()` (Dapper shares the DbContext's connection and current transaction) or `UseDapper(connectionFactory)` / `UseDapperSqlite(connectionString)` (Dapper read repositories read on their own connection, outside the transaction; the sample's form). `DapperRepositoryBase` takes a `reads` flag: `DapperReadRepository` queries through the read members, `DapperRepository` always through the unit of work's connection and transaction, so its staged writes commit with EF Core's. Microsoft.Data.Sqlite requires every command on a connection with a pending transaction to carry it, which is why the helpers always pass `Transaction`

## Telemetry

- `Diagnostics/ArcanicRepositoryDiagnostics` (public) holds the source, meter and metric names; `Diagnostics/RepositoryTelemetry` (internal, visible to the OpenTelemetry package and the test projects) holds the static `ActivitySource`, `Meter`, the two histograms and the traced paths
- Traced: `IUnitOfWork.SaveChangesAsync` (`SaveChanges {ContextType}`: the DbContext, or the connection type with Dapper only; tag `arcanic.repository.context.type`, with `entries_written`) and every repository method returning a `Task` or a `ValueTask`, named after the method without its `Async` suffix (`List ProductReadRepository`). `RepositoryTelemetry` caches the operation and span names per method and repository type. Not traced: `AddAsync`/`Update`/`Remove` (in memory only), synchronous methods, and methods with ref/out/in parameters. Repositories never call telemetry themselves: the user asked for it to be automatic, with no tracing code in the infrastructure layer (an opt-in `TraceAsync` helper was tried and removed), and the base classes don't trace their built-in reads either
- How: `src/Arcanic.Repository.SourceGenerators` (netstandard2.0, Roslyn 4.14, not a package of its own) is packed into the OpenTelemetry package under `analyzers/dotnet/cs`, so it runs in the projects that reference that package. For every concrete, non-generic class that the assembly can reach and that implements a closed `IRepository<,>`/`IReadRepository<,>` (EF Core, Dapper or hand-written: the aggregate is that interface's first type argument, and the kind is Read only when the class implements no `IRepository<,>`), and each of its interfaces that is or extends a closed `IRepository<,>`/`IReadRepository<,>` (the same set `RepositoryInterfaces.Of` registers), it writes a `file sealed` decorator in one `ArcanicRepositoryTracingDecorators.g.cs`: explicit implementations of every abstract member that forward through a cast to the member's interface. Traced methods check `RepositoryInstrumentation.IsEnabled`, and otherwise return the forwarded task as is; when enabled, a static async local function wraps the call in `StartOperation`/`Complete` (an async method restores the caller's `Activity.Current` on return, and the SQL spans nest under the span). An interface with a static abstract member, an init accessor or a pointer is skipped. A `[ModuleInitializer]` registers each decorator with `RepositoryInstrumentation.RegisterDecorator`. Nothing is generated before C# 11 (file-local types)
- `Diagnostics/RepositoryInstrumentation` and `RepositoryOperation` are public but `[EditorBrowsable(Never)]`: the generated code compiles in the user's assembly, so it can't use internals. Treat them as internal API (the OpenTelemetry package pins the exact core package version). `Diagnostics/RepositoryDecorators` is the registry: registration resolves each repository interface through `RepositoryDecorators.Resolve`, which wraps the class instance when a decorator is registered for that interface and class, and `Register` runs the repository assembly's module initializer first (`RuntimeHelpers.RunModuleConstructor`). Keep these out of a `*.EntityFrameworkCore.Internal` namespace: EF Core's analyzer reports EF1001 on any type there
- In this repository, a project reference doesn't bring the analyzer along, so the root `Directory.Build.targets` adds the generator project (`OutputItemType="Analyzer" ReferenceOutputAssembly="false"`) to every test or sample project that references `Arcanic.Repository.OpenTelemetry`: their project files stay as an app's would be, with the one reference. `Arcanic.Repository.SourceGenerators.Tests` runs the generator with `CSharpGeneratorDriver` and compiles its output, which must have no warnings
- Every instrumented member checks `IsOperationEnabled`/`IsSaveEnabled` first and reaches the traced path through a separate method, so nothing is allocated when nobody listens. Keep that shape when instrumenting another member
- `RecordException`, `DescribeWithoutMessages`, the cancellation rule (`IsCancellation`: an `OperationCanceledException` with the operation's token cancelled is not an error) and `TypeNames` are copies of Arcanic.Mediator's `MediatorTelemetry` and Arcanic.Endpoints' `EndpointTelemetry`. A fix to one belongs in the others
- Telemetry tests belong to `[Collection(TelemetryCollection.Name)]` (non-parallel, `tests/Shared/`, linked into the projects that need it): the source is process-wide, so a listener sees every concurrent test. `TelemetryCollector` listens with `ActivityListener`/`MeterListener`; `Arcanic.Repository.OpenTelemetry.Tests` uses the real SDK with in-memory exporters and resets `RecordExceptionMessages` in `Dispose`

## `EfCoreRepository.Update`

The one non-obvious piece, and the reason the IronVolt code needed per-repository overrides:

- EF Core decides Added-vs-Modified for an untracked entity found in a tracked graph (in `DetectChanges`, and in `DbSet.Update`) from whether its key looks set. A child whose `Guid` key the domain generated is taken for an existing row, and `SaveChanges` sends an `UPDATE` for a row that was never inserted (`DbUpdateConcurrencyException`, 0 rows affected)
- So `Update`, for a tracked root, turns `AutoDetectChangesEnabled` off (restoring it after), walks the aggregate's navigations from principal to dependent (`INavigation { IsOnDependent: false }`, skipping owned types and skip navigations), and `DbContext.Add`s every entity still `Detached`; tracked ones are walked recursively. Detection must be off: `Entry()` would otherwise run `DetectChanges` first and attach those children as Modified
- For a detached root it calls `DbSet.Update` (the whole graph as modified)
- Removed children are deleted by EF Core's orphan handling, which needs a required relationship
- `RepositoryTests.Update_TrackedRootWithNewClientKeyedChild_InsertsChild` and the grandchild test are the regression tests. Don't "simplify" `Update` to a no-op for tracked roots

## Registration

- `UnitOfWork` takes the scope's `IServiceProvider` and `GetRepository<T>` resolves `T` from it, so it returns the same instance as constructor injection (same `DbContext` or session). An unregistered repository throws an `InvalidOperationException` naming the registration methods. The sample's application handlers inject `IUnitOfWork` only: commands get `IProductRepository`, queries `IProductReadRepository`
- `AddArcanicRepository()` validates the configuration (`RepositoryLifetime` must be Scoped or Transient: a repository holds the scope's `DbContext` or session) and `TryAddScoped`s `IUnitOfWork`; `UseEntityFrameworkCore`/`UseDapper` add the session. The app registers the `DbContext` (or, for a Dapper read repository's own connection, that connection)
- Each repository is registered as its class, and every interface that is or extends a closed `IRepository<,>` or `IReadRepository<,>` resolves the class through a factory (one instance per scope). `RepositoryInterfaces.Of` finds them: `GetInterfaces()` plus `IsAssignableFrom`, so no reflection on unannotated types
- Registration is idempotent (`TryAdd`); the first repository registered for an interface keeps it
- `IncludeInternalTypes` defaults to `true` (unlike Arcanic.FluentValidation): infrastructure repositories are usually internal

## Conventions

- File-scoped namespaces matching folders; generic files named like `IRepository[TAggregate, TId].cs`
- `.editorconfig` holds the code style and the build enforces it: file-scoped namespaces, braces, explicit accessibility, `_camelCase` private fields, the default formatting (IDE0055) and no unused usings (IDE0005). `dotnet format` fixes most of it
- XML docs on every public member (`GenerateDocumentationFile` + `TreatWarningsAsErrors`)
- Trimming and Native AOT are not supported, but declared: the scanning methods carry `[RequiresUnreferencedCode]` (`Internal/TrimmingMessages`), `AddRepository<T>` annotates `T` with `[DynamicallyAccessedMembers]`, and `TAggregate` of `EfCoreRepository` carries EF Core's entity member requirements (`Internal/EntityTypeMembers`, a copy of EF Core's non-public constant) because `DbContext.Set<T>` demands them. The trim and AOT analyzers run on `src/`
- `ArgumentNullException.ThrowIfNull` for arguments; `ConfigureAwait(false)` on library awaits; exception messages name the fix
- Tests: `Method_Condition_Expected` names with Arrange/Act/Assert comments, plain xUnit `Assert`, fixtures under `Data/`. EF Core tests use `SqliteDatabase` (an in-memory SQLite connection per test class instance, so per test) and `TestContext.Current.CancellationToken`. The core tests (`Arcanic.Repository.Tests`) use a fake `IDbSession`. The Dapper tests use a named shared in-memory SQLite database (`Mode=Memory;Cache=Shared`, kept alive by one open connection) because the session, the DbContext and a replica connection each open their own connection

## Breaking changes and versioning

The major version follows the .NET major version (11.x for .NET 10/11), not SemVer, so a minor release may contain breaking changes; list them in `.github/release-notes/v<version>.md` with migration guidance. `VersionPrefix` lives in `src/Directory.Build.props` (the release workflow takes the version from the tag). Package validation only checks that the API is the same across target frameworks: there is no baseline version.

## Build configuration

- **`Directory.Build.props`** (root): nullable, implicit usings, `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `GenerateDocumentationFile` everywhere (IDE0005 needs it; tests and samples silence CS1591), `IsPackable=false` by default, `ContinuousIntegrationBuild` on GitHub Actions
- **`src/Directory.Build.props`**: target frameworks `net10.0;net11.0`, `IsPackable=true`, NuGet metadata, version, package validation, trim and AOT analyzers. `Arcanic.Repository.SourceGenerators` overrides it: `netstandard2.0` (a Roslyn component loads in the compiler), not packable, no package validation or trim/AOT analyzers, `EnforceExtendedAnalyzerRules`
- **`Directory.Build.targets`** (root, so tests and samples): adds the source generator as an analyzer to projects that reference the OpenTelemetry project
- **`src/Directory.Build.targets`**: `ExactProjectReferenceVersions`, which pins an add-on's dependency on the packages it references to their exact version (`[11.0.0]`)
- **`tests/Directory.Build.props`**: target frameworks, `OutputType Exe` (xunit.v3), xunit and coverlet packages
- **`samples/Directory.Build.props`**: `net11.0` only. Keep samples single-targeted: Aspire cannot start a multi-targeted project. The AppHost uses `Microsoft.NET.Sdk` with `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet`, and adds the API by path with `AddDotnetProject` (no `Projects.*` class, `Aspire.AppHost.Sdk` is deprecated). The WebApi sets no OpenTelemetry resource: Aspire names the service through `OTEL_SERVICE_NAME`
- **`Directory.Packages.props`**: central package management. EF Core, Microsoft.Data.Sqlite and Microsoft.Extensions track each target framework's release line (net10.0 → 10.0.x, net11.0 → 11.0.x); keep `Microsoft.Extensions.DependencyInjection` at least at the version EF Core pulls in, or restore fails with NU1605. The OpenTelemetry packages share one version; the library needs only `OpenTelemetry.Api.ProviderBuilderExtensions`. `Microsoft.CodeAnalysis.CSharp` (the generator and its tests) stays at a version older than the compiler of every supported SDK, so the generator loads in all of them
