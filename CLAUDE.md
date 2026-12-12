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

# Run all tests (both target frameworks; the EF Core tests run on SQLite in memory, no Docker)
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
- **`Arcanic.Repository.EntityFrameworkCore`**: `EfCoreRepository<TDbContext, TAggregate, TId>` (abstract, every member virtual, `protected DbContext` and `Set`), `EfCoreReadRepository<TDbContext, TAggregate, TId>` (abstract, every member virtual, `protected DbContext` and `Query`, an `AsNoTracking()` set that starts every query), the registration (`AddArcanicRepository<TDbContext>`, `IArcanicRepositoryBuilder`, `DefaultArcanicRepositoryBuilder`, `Configuration/ArcanicRepositoryConfiguration`, `ArcanicRepositoryBuilderExtensions`) and, in `Internal/`, `EfCoreUnitOfWork<TDbContext>`, the assembly scanner and `RepositoryInterfaces`. Depends on `Microsoft.EntityFrameworkCore` (per target framework release line), plus `Microsoft.Extensions.DependencyInjection.Abstractions` on net10.0 only (in the shared framework from .NET 11). Its telemetry lives in `Diagnostics/` (see below)
- **`Arcanic.Repository.OpenTelemetry`**: `AddTelemetry(Action<ArcanicRepositoryTelemetryOptions>?)` on the repository builder, which subscribes the source and meter to the app's providers (`ConfigureOpenTelemetryTracerProvider`/`ConfigureOpenTelemetryMeterProvider`) and sets `RepositoryTelemetry.RecordExceptionMessages`. Depends on `OpenTelemetry.Api.ProviderBuilderExtensions` only, and on exactly the same version of the EF Core package (`ExactProjectReferenceVersions`, `src/Directory.Build.targets`), because it uses its internals

Public types of all packages live in the `Arcanic.Repository` namespace (configuration in `Arcanic.Repository.Configuration`, telemetry names in `Arcanic.Repository.Diagnostics`), internals in `Arcanic.Repository.EntityFrameworkCore.Internal`, `Arcanic.Repository.Diagnostics` and `Arcanic.Repository.OpenTelemetry.Internal`. Never name a type `Repository`: it would clash with the namespace.

## Telemetry

- `Diagnostics/ArcanicRepositoryDiagnostics` (public) holds the source, meter and metric names; `Diagnostics/RepositoryTelemetry` (internal, visible to the OpenTelemetry package and the test projects) holds the static `ActivitySource`, `Meter`, the two histograms and the traced paths
- Traced: `IUnitOfWork.SaveChangesAsync` (`SaveChanges {DbContext}`, with `entries_written`) and every repository method returning a `Task`, named after the method without its `Async` suffix (`List ProductReadRepository`). `RepositoryTelemetry` caches the operation and span names per method and repository type. Not traced: `AddAsync`/`Update`/`Remove` (in memory only) and `ValueTask` methods. Repositories never call telemetry themselves: the user asked for it to be automatic, with no tracing code in the infrastructure layer (an opt-in `TraceAsync` helper was tried and removed)
- How: registration resolves each repository interface through `Diagnostics/RepositoryDecorator.Resolve`, which returns the class instance, or what the registered `RepositoryDecorator` makes of it. `AddTelemetry()` registers `TracingRepositoryDecorator` (OpenTelemetry package, `Internal/`), which wraps repositories derived from `EfCoreRepository`/`EfCoreReadRepository` in `TracingRepositoryProxy`, a `DispatchProxy`. The proxy starts the span (`RepositoryTelemetry.StartOperation`), invokes the method through `RepositoryMethod` (a delegate compiled from an expression tree once per interface method and cached with whether the method is traced; reflection only for methods with ref or out parameters), restores the caller's `Activity.Current` once the method returns its task (the method's state machine keeps the span as current, so SQL spans nest), and ends the span in an `ExecuteSynchronously` continuation of the method's own task. Without dynamic code (Native AOT), the decorator returns the repository unwrapped. Keep the decorator out of a `*.EntityFrameworkCore.Internal` namespace: EF Core's analyzer reports EF1001 on any type there
- The built-in reads (`GetByIdAsync`, `ExistsAsync`, `CountAsync`) also trace themselves, for apps without the proxy (no `AddTelemetry()`, Native AOT, a repository resolved by class). `RepositoryTelemetry.ShouldTraceOperation(this)` skips that when the proxy is tracing the call: the proxy sets the `[ThreadStatic]` `TracedRepository` around the synchronous part of the call
- Every instrumented member checks `IsOperationEnabled`/`IsSaveEnabled` (or `ShouldTraceOperation`) first and reaches the traced path through a separate private method, so the closure is only allocated when something listens. Keep that shape when instrumenting another member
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

- `EfCoreUnitOfWork` takes the scope's `IServiceProvider` and `GetRepository<T>` resolves `T` from it, so it returns the same instance as constructor injection (same `DbContext`). An unregistered repository throws an `InvalidOperationException` naming the registration methods. The sample's application handlers inject `IUnitOfWork` only: commands get `IProductRepository`, queries `IProductReadRepository`
- `AddArcanicRepository<TDbContext>` validates the configuration (`RepositoryLifetime` must be Scoped or Transient: a repository holds the scope's `DbContext`) and `TryAddScoped`s `IUnitOfWork`. The app registers the `DbContext`
- Each repository is registered as its class, and every interface that is or extends a closed `IRepository<,>` or `IReadRepository<,>` resolves the class through a factory (one instance per scope). `RepositoryInterfaces.Of` finds them: `GetInterfaces()` plus `IsAssignableFrom`, so no reflection on unannotated types
- Registration is idempotent (`TryAdd`); the first repository registered for an interface keeps it
- `IncludeInternalTypes` defaults to `true` (unlike Arcanic.FluentValidation): infrastructure repositories are usually internal

## Conventions

- File-scoped namespaces matching folders; generic files named like `IRepository[TAggregate, TId].cs`
- `.editorconfig` holds the code style and the build enforces it: file-scoped namespaces, braces, explicit accessibility, `_camelCase` private fields, the default formatting (IDE0055) and no unused usings (IDE0005). `dotnet format` fixes most of it
- XML docs on every public member (`GenerateDocumentationFile` + `TreatWarningsAsErrors`)
- Trimming and Native AOT are not supported, but declared: the scanning methods carry `[RequiresUnreferencedCode]` (`Internal/TrimmingMessages`), `AddRepository<T>` annotates `T` with `[DynamicallyAccessedMembers]`, and `TAggregate` of `EfCoreRepository` carries EF Core's entity member requirements (`Internal/EntityTypeMembers`, a copy of EF Core's non-public constant) because `DbContext.Set<T>` demands them. The trim and AOT analyzers run on `src/`
- `ArgumentNullException.ThrowIfNull` for arguments; `ConfigureAwait(false)` on library awaits; exception messages name the fix
- Tests: `Method_Condition_Expected` names with Arrange/Act/Assert comments, plain xUnit `Assert`, fixtures under `Data/`. EF Core tests use `SqliteDatabase` (an in-memory SQLite connection per test class instance, so per test) and `TestContext.Current.CancellationToken`

## Breaking changes and versioning

The major version follows the .NET major version (11.x for .NET 10/11), not SemVer, so a minor release may contain breaking changes; list them in `.github/release-notes/v<version>.md` with migration guidance. `VersionPrefix` lives in `src/Directory.Build.props` (the release workflow takes the version from the tag). Package validation only checks that the API is the same across target frameworks: there is no baseline version.

## Build configuration

- **`Directory.Build.props`** (root): nullable, implicit usings, `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `GenerateDocumentationFile` everywhere (IDE0005 needs it; tests and samples silence CS1591), `IsPackable=false` by default, `ContinuousIntegrationBuild` on GitHub Actions
- **`src/Directory.Build.props`**: target frameworks `net10.0;net11.0`, `IsPackable=true`, NuGet metadata, version, package validation, trim and AOT analyzers
- **`src/Directory.Build.targets`**: `ExactProjectReferenceVersions`, which pins an add-on's dependency on the packages it references to their exact version (`[11.0.0]`)
- **`tests/Directory.Build.props`**: target frameworks, `OutputType Exe` (xunit.v3), xunit and coverlet packages
- **`samples/Directory.Build.props`**: `net11.0` only. Keep samples single-targeted: Aspire cannot start a multi-targeted project. The AppHost uses `Microsoft.NET.Sdk` with `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet`, and adds the API by path with `AddDotnetProject` (no `Projects.*` class, `Aspire.AppHost.Sdk` is deprecated). The WebApi sets no OpenTelemetry resource: Aspire names the service through `OTEL_SERVICE_NAME`
- **`Directory.Packages.props`**: central package management. EF Core and Microsoft.Extensions track each target framework's release line (net10.0 → 10.0.x, net11.0 → 11.0.x); keep `Microsoft.Extensions.DependencyInjection` at least at the version EF Core pulls in, or restore fails with NU1605. The OpenTelemetry packages share one version; the library needs only `OpenTelemetry.Api.ProviderBuilderExtensions`
