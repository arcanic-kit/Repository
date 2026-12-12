using System.Diagnostics;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.EntityFrameworkCore.Tests.Data;
using Arcanic.Repository.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.EntityFrameworkCore.Tests;

[Collection(TelemetryCollection.Name)]
public sealed class TelemetryTests : IDisposable
{
    private readonly SqliteDatabase _database = new();
    private readonly TelemetryCollector _telemetry = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _telemetry.Dispose();
        _database.Dispose();

        // Tests that change it restore the default for the others.
        RepositoryTelemetry.RecordExceptionMessages = true;
    }

    [Fact]
    public async Task SaveChangesAsync_WhenListened_RecordsSaveSpanWithEntriesWritten()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var productRepository = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var product = Product.Create("Laptop");
        product.AddVariant("LAP-13");
        await productRepository.AddAsync(product, CancellationToken);

        // Act
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        var span = _telemetry.Span("SaveChanges ShopDbContext");
        Assert.Equal(ActivityKind.Internal, span.Kind);
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
        Assert.Equal(typeof(ShopDbContext).FullName, span.GetTagItem("arcanic.repository.db_context.type"));
        Assert.Equal(2, span.GetTagItem("arcanic.repository.save.entries_written"));
    }

    [Fact]
    public async Task SaveChangesAsync_WhenListened_RecordsSaveDuration()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.True(measurement.Value >= 0);
        Assert.Equal(typeof(ShopDbContext).FullName, measurement.Tags["arcanic.repository.db_context.type"]);
        Assert.False(measurement.Tags.ContainsKey("error.type"));
    }

    [Fact]
    public async Task SaveChangesAsync_Fails_RecordsTheError()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var productRepository = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await productRepository.AddAsync(CreateProductWithoutName(), CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        var span = _telemetry.Span("SaveChanges ShopDbContext");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(exception.Message, span.StatusDescription);
        Assert.Equal(typeof(DbUpdateException).FullName, span.GetTagItem("error.type"));
        Assert.Null(span.GetTagItem("arcanic.repository.save.entries_written"));
        Assert.Single(span.Events, static e => e.Name == "exception");

        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.Equal(typeof(DbUpdateException).FullName, measurement.Tags["error.type"]);
    }

    [Fact]
    public async Task SaveChangesAsync_FailsWithExceptionMessagesDisabled_LeavesTheMessageOut()
    {
        // Arrange
        RepositoryTelemetry.RecordExceptionMessages = false;
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var productRepository = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await productRepository.AddAsync(CreateProductWithoutName(), CancellationToken);

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(CancellationToken));

        // Assert
        var span = _telemetry.Span("SaveChanges ShopDbContext");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Null(span.StatusDescription);

        var exceptionEvent = Assert.Single(span.Events, static e => e.Name == "exception");
        Assert.DoesNotContain(exceptionEvent.Tags, static tag => tag.Key == "exception.message");
        var stackTrace = Assert.IsType<string>(Assert.Single(exceptionEvent.Tags, static tag => tag.Key == "exception.stacktrace").Value);
        Assert.StartsWith(typeof(DbUpdateException).FullName!, stackTrace, StringComparison.Ordinal);
        Assert.DoesNotContain(exception.Message, stackTrace, StringComparison.Ordinal);
        Assert.DoesNotContain(exception.InnerException!.Message, stackTrace, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveChangesAsync_CancelledByItsToken_IsNotAnError()
    {
        // Arrange
        await using var provider = BuildProvider();
        await using var scope = provider.CreateAsyncScope();
        var categoryRepository = scope.ServiceProvider.GetRequiredService<IRepository<Category, int>>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await categoryRepository.AddAsync(new Category("Computers"), CancellationToken);

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => unitOfWork.SaveChangesAsync(cancellation.Token));

        // Assert
        var span = _telemetry.Span("SaveChanges ShopDbContext");
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
        Assert.Null(span.GetTagItem("error.type"));

        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.False(measurement.Tags.ContainsKey("error.type"));
    }

    [Fact]
    public async Task GetByIdAsync_WriteRepository_RecordsOperationSpanAndDuration()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productRepository = new ProductRepository(context);

        // Act
        var found = await productRepository.GetByIdAsync(product.Id, CancellationToken);

        // Assert
        Assert.NotNull(found);

        var span = _telemetry.Span("GetById ProductRepository");
        Assert.Equal("GetById", span.GetTagItem("arcanic.repository.operation"));
        Assert.Equal("Write", span.GetTagItem("arcanic.repository.kind"));
        Assert.Equal(typeof(ProductRepository).FullName, span.GetTagItem("arcanic.repository.type"));
        Assert.Equal(typeof(Product).FullName, span.GetTagItem("arcanic.repository.aggregate.type"));

        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.OperationDurationMetricName));
        Assert.Equal("GetById", measurement.Tags["arcanic.repository.operation"]);
        Assert.Equal("Write", measurement.Tags["arcanic.repository.kind"]);
        Assert.Equal(typeof(ProductRepository).FullName, measurement.Tags["arcanic.repository.type"]);
        Assert.Equal(typeof(Product).FullName, measurement.Tags["arcanic.repository.aggregate.type"]);
    }

    [Fact]
    public async Task ReadRepository_BuiltInReads_RecordOneSpanEach()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productReadRepository = new ProductReadRepository(context);

        // Act
        await productReadRepository.GetByIdAsync(product.Id, CancellationToken);
        await productReadRepository.ExistsAsync(product.Id, CancellationToken);
        await productReadRepository.CountAsync(CancellationToken);

        // Assert
        Assert.Equal(
            ["GetById ProductReadRepository", "Exists ProductReadRepository", "Count ProductReadRepository"],
            _telemetry.Activities.Select(static activity => activity.DisplayName));
        Assert.All(_telemetry.Activities, static activity => Assert.Equal("Read", activity.GetTagItem("arcanic.repository.kind")));
        Assert.Equal(
            ["GetById", "Exists", "Count"],
            _telemetry.Measurements(ArcanicRepositoryDiagnostics.OperationDurationMetricName).Select(static m => m.Tags["arcanic.repository.operation"]));
    }

    [Fact]
    public async Task ReadRepository_BuiltInReadsWhenListened_ReturnTheSameResults()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productReadRepository = new ProductReadRepository(context);

        // Act
        var found = await productReadRepository.GetByIdAsync(product.Id, CancellationToken);
        var exists = await productReadRepository.ExistsAsync(product.Id, CancellationToken);
        var missing = await productReadRepository.ExistsAsync(Guid.NewGuid(), CancellationToken);
        var count = await productReadRepository.CountAsync(CancellationToken);

        // Assert
        Assert.Equal(product.Id, found?.Id);
        Assert.Equal(EntityState.Detached, context.Entry(found!).State);
        Assert.True(exists);
        Assert.False(missing);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ReadRepository_ReadFails_RecordsTheError()
    {
        // Arrange
        var context = _database.CreateContext();
        var categoryReadRepository = new CategoryReadRepository(context);
        await context.DisposeAsync();

        // Act
        await Assert.ThrowsAsync<ObjectDisposedException>(() => categoryReadRepository.CountAsync(CancellationToken));

        // Assert
        var span = _telemetry.Span("Count CategoryReadRepository");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(ObjectDisposedException).FullName, span.GetTagItem("error.type"));

        var measurement = Assert.Single(_telemetry.Measurements(ArcanicRepositoryDiagnostics.OperationDurationMetricName));
        Assert.Equal(typeof(ObjectDisposedException).FullName, measurement.Tags["error.type"]);
    }

    [Fact]
    public async Task GetByIdAsync_UnderACurrentActivity_IsItsChildAndRestoresIt()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productRepository = new ProductRepository(context);
        using var parent = new Activity("Request").Start();

        // Act
        await productRepository.GetByIdAsync(product.Id, CancellationToken);

        // Assert
        var span = _telemetry.Span("GetById ProductRepository");
        Assert.Equal(parent.TraceId, span.TraceId);
        Assert.Equal(parent.SpanId, span.ParentSpanId);
        Assert.Same(parent, Activity.Current);
    }

    [Fact]
    public async Task GetByIdAsync_WhileTheTracingProxyTracesTheCall_DoesNotTraceItself()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productRepository = new ProductRepository(context);
        RepositoryTelemetry.TracedRepository = productRepository;

        // Act
        try
        {
            await productRepository.GetByIdAsync(product.Id, CancellationToken);
        }
        finally
        {
            RepositoryTelemetry.TracedRepository = null;
        }

        // Assert
        Assert.Empty(_telemetry.Activities);
        Assert.Empty(_telemetry.Measurements(ArcanicRepositoryDiagnostics.OperationDurationMetricName));
    }

    [Fact]
    public async Task CustomQuery_WithoutTheTracingProxy_HasNoSpan()
    {
        // Arrange
        var product = await SeedProductAsync();
        await using var context = _database.CreateContext();
        var productRepository = new ProductRepository(context);

        // Act
        await productRepository.GetWithVariantsAsync(product.Id, CancellationToken);

        // Assert
        Assert.Empty(_telemetry.Activities);
        Assert.Empty(_telemetry.Measurements(ArcanicRepositoryDiagnostics.OperationDurationMetricName));
    }

    [Fact]
    public void IsEnabled_WithoutListeners_IsFalse()
    {
        // Arrange
        _telemetry.Dispose();

        // Act & Assert
        Assert.False(RepositoryTelemetry.IsOperationEnabled);
        Assert.False(RepositoryTelemetry.IsSaveEnabled);
    }

    private async Task<Product> SeedProductAsync()
    {
        var product = Product.Create("Laptop");

        await using (var context = _database.CreateContext())
        {
            context.Add(product);
            await context.SaveChangesAsync(CancellationToken);
        }

        // Seeding goes through the context directly, but start every test from an empty collector anyway.
        Assert.Empty(_telemetry.Activities);
        return product;
    }

    private ServiceProvider BuildProvider()
    {
        var services = _database.CreateServices();
        services.AddArcanicRepository<ShopDbContext>().AddRepositoriesFromAssemblyContaining<TelemetryTests>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static Product CreateProductWithoutName()
    {
        var product = Product.Create("placeholder");
        product.Rename(null!);
        return product;
    }
}
