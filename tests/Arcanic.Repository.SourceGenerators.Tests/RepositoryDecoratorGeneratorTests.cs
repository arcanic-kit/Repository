using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Arcanic.Repository.SourceGenerators.Tests;

public sealed class RepositoryDecoratorGeneratorTests
{
    // Shared by the sources below. They keep to C# 10, so the language version test can compile them too.
    private const string Usings = """
        using System;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using Arcanic.Repository;
        using Arcanic.Repository.Abstractions;
        using Microsoft.EntityFrameworkCore;

        """;

    private const string Shop = Usings + """
        namespace Shop;

        public sealed class Product : AggregateRoot<Guid>
        {
            public string Name { get; private set; } = string.Empty;
        }

        public sealed class ShopDbContext : DbContext
        {
            public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options)
            {
            }
        }

        public interface IProductRepository : IRepository<Product, Guid>
        {
            Task<Product?> FindByNameAsync(string name, CancellationToken cancellationToken = default);
        }

        internal sealed class ProductRepository : EfCoreRepository<ShopDbContext, Product, Guid>, IProductRepository
        {
            public ProductRepository(ShopDbContext dbContext) : base(dbContext)
            {
            }

            public Task<Product?> FindByNameAsync(string name, CancellationToken cancellationToken = default) =>
                Set.FirstOrDefaultAsync(product => product.Name == name, cancellationToken);
        }

        public interface IProductReadRepository : IReadRepository<Product, Guid>
        {
        }

        public sealed class ProductReadRepository : EfCoreReadRepository<ShopDbContext, Product, Guid>, IProductReadRepository
        {
            public ProductReadRepository(ShopDbContext dbContext) : base(dbContext)
            {
            }
        }

        """;

    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path))
            .ToArray();

    [Fact]
    public void Generate_Repositories_RegistersADecoratorPerRepositoryInterface()
    {
        // Act
        var generated = GenerateAndCompile(Shop);

        // Assert
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", generated);
        Assert.Contains("file sealed class ProductRepositoryIProductRepositoryTracingDecorator : global::Shop.IProductRepository", generated);
        Assert.Contains("file sealed class ProductRepositoryIRepositoryTracingDecorator : global::Arcanic.Repository.Abstractions.IRepository<global::Shop.Product, global::System.Guid>", generated);
        Assert.Contains("file sealed class ProductReadRepositoryIProductReadRepositoryTracingDecorator : global::Shop.IProductReadRepository", generated);
        Assert.Contains("file sealed class ProductReadRepositoryIReadRepositoryTracingDecorator : global::Arcanic.Repository.Abstractions.IReadRepository<global::Shop.Product, global::System.Guid>", generated);
        Assert.Equal(4, Occurrences(generated, "RepositoryInstrumentation.RegisterDecorator("));
    }

    [Fact]
    public void Generate_Repositories_TracesAsynchronousMethodsButAddAsync()
    {
        // Act
        var generated = GenerateAndCompile(Shop);

        // Assert
        Assert.Contains("typeof(global::Shop.ProductRepository), typeof(global::Shop.Product), false, \"FindByNameAsync\", cancellationToken)", generated);
        Assert.Contains("typeof(global::Shop.ProductRepository), typeof(global::Shop.Product), false, \"GetByIdAsync\", cancellationToken)", generated);
        Assert.Contains("typeof(global::Shop.ProductReadRepository), typeof(global::Shop.Product), true, \"CountAsync\", cancellationToken)", generated);
        Assert.DoesNotContain("\"AddAsync\"", generated);
        Assert.DoesNotContain("\"Update\"", generated);
        Assert.DoesNotContain("\"Remove\"", generated);
    }

    [Fact]
    public void Generate_InterfaceWithEveryKindOfMember_Compiles()
    {
        // Arrange
        const string Source = Usings + """
            namespace Workshop;

            public sealed class Widget : AggregateRoot<int>
            {
            }

            public sealed class WorkshopDbContext : DbContext
            {
                public WorkshopDbContext(DbContextOptions<WorkshopDbContext> options) : base(options)
                {
                }
            }

            public interface IWidgetRepository : IReadRepository<Widget, int>
            {
                ValueTask<int> CountAsync(string @class, CancellationToken cancellationToken);
                ValueTask TouchAsync();
                Task<T?> FindAsync<T>(int id) where T : class;
                Task<T?> DefaultAsync<T>();
                Task<T> StructAsync<T>() where T : struct;
                Task<(int Count, string? Name)> TupleAsync(ReadOnlyMemory<byte> data);
                void Reset();
                bool TryGet(int id, out Widget? widget);
                void Bump(ref int counter);
                int Measure(in int value);
                ref int Slot();
                string Name { get; set; }
                int Version { get; }
                Widget? this[int index] { get; set; }
                event EventHandler? Changed;
                string Describe() => "widget";
            }

            internal sealed class WidgetRepository : EfCoreReadRepository<WorkshopDbContext, Widget, int>, IWidgetRepository
            {
                private int _slot;

                public WidgetRepository(WorkshopDbContext dbContext) : base(dbContext)
                {
                }

                public string Name { get; set; } = string.Empty;
                public int Version => 1;
                public Widget? this[int index] { get => null; set { } }
                public event EventHandler? Changed;

                public ValueTask<int> CountAsync(string @class, CancellationToken cancellationToken) => new(0);
                public ValueTask TouchAsync() => default;
                public Task<T?> FindAsync<T>(int id) where T : class => Task.FromResult<T?>(null);
                public Task<T?> DefaultAsync<T>() => Task.FromResult<T?>(default);
                public Task<T> StructAsync<T>() where T : struct => Task.FromResult(default(T));
                public Task<(int Count, string? Name)> TupleAsync(ReadOnlyMemory<byte> data) => Task.FromResult((data.Length, (string?)null));
                public void Reset() => Changed?.Invoke(this, EventArgs.Empty);
                public bool TryGet(int id, out Widget? widget) { widget = null; return false; }
                public void Bump(ref int counter) => counter++;
                public int Measure(in int value) => value;
                public ref int Slot() => ref _slot;
            }

            """;

        // Act
        var generated = GenerateAndCompile(Source);

        // Assert
        Assert.Contains("file sealed class WidgetRepositoryIWidgetRepositoryTracingDecorator", generated);
        Assert.Contains("\"CountAsync\", cancellationToken)", generated);
        Assert.Contains("\"TouchAsync\", default)", generated);
        Assert.Contains("\"FindAsync\", default)", generated);
        Assert.Contains("\"DefaultAsync\", default)", generated);
        Assert.Contains("\"TupleAsync\", default)", generated);
        Assert.DoesNotContain("\"Describe\"", generated);
        Assert.DoesNotContain("Describe()", generated);
    }

    [Fact]
    public void Generate_DapperRepositories_TracesThemLikeEntityFrameworkCoreOnes()
    {
        // Arrange
        const string Source = Usings + """
            namespace Ledger;

            public sealed class Account : AggregateRoot<long>
            {
            }

            public interface IAccountRepository : IRepository<Account, long>
            {
            }

            internal sealed class AccountRepository : DapperRepository<Account, long>, IAccountRepository
            {
                public AccountRepository(IDbSession session) : base(session)
                {
                }

                public override Task AddAsync(Account aggregate, CancellationToken cancellationToken = default)
                {
                    Stage("INSERT INTO Account (Id) VALUES (@Id)", aggregate);
                    return Task.CompletedTask;
                }

                public override void Update(Account aggregate)
                {
                }
            }

            public interface IAccountReadRepository : IReadRepository<Account, long>
            {
            }

            internal sealed class AccountReadRepository : DapperReadRepository<Account, long>, IAccountReadRepository
            {
                public AccountReadRepository(IDbSession session) : base(session)
                {
                }
            }

            """;

        // Act
        var generated = GenerateAndCompile(Source);

        // Assert
        Assert.Contains("file sealed class AccountRepositoryIAccountRepositoryTracingDecorator", generated);
        Assert.Contains("file sealed class AccountReadRepositoryIAccountReadRepositoryTracingDecorator", generated);
        Assert.Contains("typeof(global::Ledger.AccountRepository), typeof(global::Ledger.Account), false, \"GetByIdAsync\", cancellationToken)", generated);
        Assert.Contains("typeof(global::Ledger.AccountReadRepository), typeof(global::Ledger.Account), true, \"ExistsAsync\", cancellationToken)", generated);
        Assert.DoesNotContain("\"AddAsync\"", generated);
    }

    [Fact]
    public void Generate_HandWrittenRepository_TracesIt()
    {
        // Arrange
        const string Source = Usings + """
            namespace Ledger;

            public sealed class Account : AggregateRoot<long>
            {
            }

            public sealed class InMemoryAccountReadRepository : IReadRepository<Account, long>
            {
                public Task<Account?> GetByIdAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult<Account?>(null);

                public Task<bool> ExistsAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult(false);

                public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
            }

            """;

        // Act
        var generated = GenerateAndCompile(Source);

        // Assert
        Assert.Contains("file sealed class InMemoryAccountReadRepositoryIReadRepositoryTracingDecorator", generated);
        Assert.Contains("typeof(global::Ledger.InMemoryAccountReadRepository), typeof(global::Ledger.Account), true, \"CountAsync\", cancellationToken)", generated);
    }

    [Fact]
    public void Generate_InterfaceWithAStaticAbstractMember_DecoratesOnlyTheOtherInterfaces()
    {
        // Arrange
        const string Source = Usings + """
            namespace Workshop;

            public sealed class Gadget : AggregateRoot<int>
            {
            }

            public sealed class WorkshopDbContext : DbContext
            {
                public WorkshopDbContext(DbContextOptions<WorkshopDbContext> options) : base(options)
                {
                }
            }

            public interface IGadgetRepository : IRepository<Gadget, int>
            {
                static abstract string Kind { get; }
            }

            internal sealed class GadgetRepository : EfCoreRepository<WorkshopDbContext, Gadget, int>, IGadgetRepository
            {
                public GadgetRepository(WorkshopDbContext dbContext) : base(dbContext)
                {
                }

                public static string Kind => "gadget";
            }

            """;

        // Act
        var generated = GenerateAndCompile(Source);

        // Assert
        Assert.Contains("GadgetRepositoryIRepositoryTracingDecorator", generated);
        Assert.DoesNotContain("GadgetRepositoryIGadgetRepositoryTracingDecorator", generated);
    }

    [Fact]
    public void Generate_ClassesItCannotDecorate_WritesNothing()
    {
        // Arrange
        const string Source = Usings + """
            namespace Workshop;

            public sealed class Gadget : AggregateRoot<int>
            {
            }

            public sealed class WorkshopDbContext : DbContext
            {
                public WorkshopDbContext(DbContextOptions<WorkshopDbContext> options) : base(options)
                {
                }
            }

            public abstract class GadgetRepositoryBase : EfCoreRepository<WorkshopDbContext, Gadget, int>
            {
                protected GadgetRepositoryBase(WorkshopDbContext dbContext) : base(dbContext)
                {
                }
            }

            public sealed class GenericRepository<TContext> : EfCoreRepository<TContext, Gadget, int>
                where TContext : DbContext
            {
                public GenericRepository(TContext dbContext) : base(dbContext)
                {
                }
            }

            public static class Container
            {
                private sealed class HiddenRepository : EfCoreRepository<WorkshopDbContext, Gadget, int>
                {
                    public HiddenRepository(WorkshopDbContext dbContext) : base(dbContext)
                    {
                    }
                }
            }

            public sealed class Service : IDisposable
            {
                public void Dispose()
                {
                }
            }

            """;

        // Act
        var (_, run) = Generate(Source, LanguageVersion.Latest);

        // Assert
        Assert.Empty(run.GeneratedTrees);
    }

    [Fact]
    public void Generate_BeforeCSharp11_WritesNothing()
    {
        // Act: file-local types need C# 11.
        var (output, run) = Generate(Shop, LanguageVersion.CSharp10);

        // Assert
        Assert.Empty(run.GeneratedTrees);
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [Fact]
    public void Generate_AfterAnEditOutsideTheRepositories_ReusesTheOutput()
    {
        // Arrange
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var compilation = CreateCompilation(Shop, parseOptions);
        GeneratorDriver driver = CreateDriver(parseOptions);
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        // Act
        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
            "namespace Shop; public sealed class Clock { public System.DateTime Now => System.DateTime.UtcNow; }",
            parseOptions,
            cancellationToken: TestContext.Current.CancellationToken));
        driver = driver.RunGenerators(edited, TestContext.Current.CancellationToken);

        // Assert
        var outputs = driver.GetRunResult().Results.Single().TrackedOutputSteps.SelectMany(static step => step.Value).SelectMany(static step => step.Outputs);
        Assert.All(outputs, static output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
    }

    private static string GenerateAndCompile(string source)
    {
        var (output, run) = Generate(source, LanguageVersion.Latest);

        var errors = output.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)
            .Select(static diagnostic => diagnostic.ToString())
            .ToList();
        Assert.Empty(errors);

        return Assert.Single(run.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
    }

    private static (Compilation Output, GeneratorDriverRunResult Run) Generate(string source, LanguageVersion languageVersion)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var driver = CreateDriver(parseOptions).RunGeneratorsAndUpdateCompilation(
            CreateCompilation(source, parseOptions),
            out var output,
            out var diagnostics,
            TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
        return (output, driver.GetRunResult());
    }

    private static CSharpCompilation CreateCompilation(string source, CSharpParseOptions parseOptions) =>
        CSharpCompilation.Create(
            "Repositories",
            [CSharpSyntaxTree.ParseText(source, parseOptions, cancellationToken: TestContext.Current.CancellationToken)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static CSharpGeneratorDriver CreateDriver(CSharpParseOptions parseOptions) =>
        CSharpGeneratorDriver.Create(
            [new RepositoryDecoratorGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    private static int Occurrences(string text, string value)
    {
        var count = 0;

        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
