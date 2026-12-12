using System.Diagnostics;
using Arcanic.Repository.Abstractions;
using Arcanic.Repository.Diagnostics;
using Arcanic.Repository.OpenTelemetry.Tests.Data;
using Arcanic.Repository.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Arcanic.Repository.OpenTelemetry.Tests;

/// <summary>
/// Exercises <c>AddTelemetry()</c> against the OpenTelemetry SDK.
/// </summary>
/// <remarks>
/// The tests of a class run one at a time, and <see cref="TelemetryCollection"/> runs on its own, so each test's
/// providers see only its own calls. Metrics are exported only when a test flushes them.
/// </remarks>
[Collection(TelemetryCollection.Name)]
public sealed class OpenTelemetryIntegrationTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly List<Activity> _spans = [];
    private readonly List<Metric> _metrics = [];

    public OpenTelemetryIntegrationTests() => _connection.Open();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddTelemetry_ExportsSaveAndReadSpansAndMetrics()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());

        // Act
        var order = await PlaceOrderAsync(provider, "SO-1");
        await ReadOrderAsync(provider, order.Id);

        // Assert
        Assert.Equal(["SaveChanges OrdersDbContext", "GetById OrderReadRepository"], RepositorySpanNames());
        Assert.NotEmpty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.NotEmpty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.OperationDurationMetricName));
    }

    [Fact]
    public async Task WithoutAddTelemetry_ExportsNoRepositoryTelemetry()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static _ => { });

        // Act
        var order = await PlaceOrderAsync(provider, "SO-1");
        await ReadOrderAsync(provider, order.Id);

        // Assert
        Assert.Empty(RepositorySpanNames());
        Assert.Empty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.SaveDurationMetricName));
        Assert.Empty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.OperationDurationMetricName));
    }

    [Fact]
    public async Task AddTelemetry_WithMetricsDisabled_ExportsSpansOnly()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry(static options => options.EnableMetrics = false));

        // Act
        await PlaceOrderAsync(provider, "SO-1");

        // Assert
        Assert.Equal(["SaveChanges OrdersDbContext"], RepositorySpanNames());
        Assert.Empty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.SaveDurationMetricName));
    }

    [Fact]
    public async Task AddTelemetry_WithTracingDisabled_ExportsMetricsOnly()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry(static options => options.EnableTracing = false));

        // Act
        await PlaceOrderAsync(provider, "SO-1");

        // Assert
        Assert.Empty(RepositorySpanNames());
        Assert.NotEmpty(ExportedPoints(provider, ArcanicRepositoryDiagnostics.SaveDurationMetricName));
    }

    [Fact]
    public async Task AddTelemetry_RepositoryOwnQuery_ExportsSpanNamedAfterTheMethod()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await PlaceOrderAsync(provider, "SO-2");
        await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IOrderReadRepository>();

        // Act
        var numbers = await orderReadRepository.ListNumbersAsync(CancellationToken);

        // Assert
        Assert.Equal(["SO-1", "SO-2"], numbers);

        var span = Assert.Single(_spans, static span => span.DisplayName == "ListNumbers OrderReadRepository");
        Assert.Equal("ListNumbers", span.GetTagItem("arcanic.repository.operation"));
        Assert.Equal("Read", span.GetTagItem("arcanic.repository.kind"));
        Assert.Equal("Arcanic.Repository.OpenTelemetry.Tests.Data.OrderReadRepository", span.GetTagItem("arcanic.repository.type"));
        Assert.Equal(typeof(Order).FullName, span.GetTagItem("arcanic.repository.aggregate.type"));
        Assert.Contains(
            ExportedPoints(provider, ArcanicRepositoryDiagnostics.OperationDurationMetricName),
            static point => HasTag(point, "arcanic.repository.operation", "ListNumbers"));
    }

    [Fact]
    public async Task AddTelemetry_DapperReadRepository_ExportsReadSpansLikeEntityFrameworkCoreOnes()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await PlaceOrderAsync(provider, "SO-2");
        await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IOrderDapperReadRepository>();

        // Act
        var numbers = await orderReadRepository.ListNumbersAsync(CancellationToken);
        var count = await orderReadRepository.CountAsync(CancellationToken);

        // Assert
        Assert.Equal(["SO-1", "SO-2"], numbers);
        Assert.Equal(2, count);
        Assert.IsNotType<OrderDapperReadRepository>(orderReadRepository);

        var span = Assert.Single(_spans, static span => span.DisplayName == "ListNumbers OrderDapperReadRepository");
        Assert.Equal("Read", span.GetTagItem("arcanic.repository.kind"));
        Assert.Equal("Arcanic.Repository.OpenTelemetry.Tests.Data.OrderDapperReadRepository", span.GetTagItem("arcanic.repository.type"));
        Assert.Equal(typeof(Order).FullName, span.GetTagItem("arcanic.repository.aggregate.type"));
        Assert.Single(_spans, static span => span.DisplayName == "Count OrderDapperReadRepository");
    }

    [Fact]
    public async Task AddTelemetry_DapperQuery_ExportsItsSqlUnderTheRepositorySpan()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IOrderDapperReadRepository>();

        // Act
        await orderReadRepository.ListNumbersAsync(CancellationToken);

        // Assert
        var repositorySpan = Assert.Single(_spans, static span => span.DisplayName == "ListNumbers OrderDapperReadRepository");
        var sqlSpan = Assert.Single(_spans, static span => span.Source.Name == ArcanicRepositoryDiagnostics.SqlActivitySourceName);
        Assert.Equal("SELECT Order", sqlSpan.DisplayName);
        Assert.Equal(ActivityKind.Client, sqlSpan.Kind);
        Assert.Equal(repositorySpan.SpanId, sqlSpan.ParentSpanId);
        Assert.Equal("sqlite", sqlSpan.GetTagItem("db.system.name"));
        Assert.Equal("Order", sqlSpan.GetTagItem("db.collection.name"));
        Assert.Equal("SELECT Number FROM \"Order\" ORDER BY Number", sqlSpan.GetTagItem("db.query.text"));
    }

    [Fact]
    public async Task AddTelemetry_WithSqlTracingDisabled_ExportsNoSqlSpans()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry(static options => options.EnableSqlTracing = false));
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<IOrderDapperReadRepository>().ListNumbersAsync(CancellationToken);

        // Assert
        Assert.Single(_spans, static span => span.DisplayName == "ListNumbers OrderDapperReadRepository");
        Assert.DoesNotContain(_spans, static span => span.Source.Name == ArcanicRepositoryDiagnostics.SqlActivitySourceName);
    }

    [Fact]
    public async Task AddTelemetry_MethodReturningTask_ExportsSpan()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();
        var orderRepository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();

        // Act
        await orderRepository.WarmUpAsync(CancellationToken);

        // Assert
        var span = Assert.Single(_spans, static span => span.DisplayName == "WarmUp OrderRepository");
        Assert.Equal("Write", span.GetTagItem("arcanic.repository.kind"));
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
    }

    [Fact]
    public async Task AddTelemetry_RepositoryQueryFails_ExportsTheError()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();
        var orderRepository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => orderRepository.GetByNumberAsync("missing", CancellationToken));

        // Assert
        var span = Assert.Single(_spans, static span => span.DisplayName == "GetByNumber OrderRepository");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, span.GetTagItem("error.type"));
        Assert.Contains(
            ExportedPoints(provider, ArcanicRepositoryDiagnostics.OperationDurationMetricName),
            static point => HasTag(point, "error.type", typeof(InvalidOperationException).FullName));
    }

    [Fact]
    public async Task AddTelemetry_RepositoryQueryCancelled_IsNotAnError()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => orderReadRepository.ListNumbersAsync(cancellation.Token));

        // Assert
        var span = Assert.Single(_spans, static span => span.DisplayName == "ListNumbers OrderReadRepository");
        Assert.Equal(ActivityStatusCode.Unset, span.Status);
        Assert.Null(span.GetTagItem("error.type"));
    }

    [Fact]
    public async Task AddTelemetry_RepositoryMethod_RunsInsideItsSpanUnderTheCallersActivity()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();
        using var parent = new Activity("Request").Start();

        // Act
        var currentSpanName = await orderReadRepository.CurrentSpanNameAsync();

        // Assert
        Assert.Equal("CurrentSpanName OrderReadRepository", currentSpanName);
        Assert.Same(parent, Activity.Current);

        var span = Assert.Single(_spans, static span => span.DisplayName == "CurrentSpanName OrderReadRepository");
        Assert.Equal(parent.SpanId, span.ParentSpanId);
    }

    [Fact]
    public async Task AddTelemetry_MethodReturningValueTask_ExportsSpan()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();

        // Act
        var count = await orderReadRepository.CountWithPrefixAsync("SO-", CancellationToken);

        // Assert
        Assert.Equal(1, count);
        var span = Assert.Single(_spans, static span => span.DisplayName == "CountWithPrefix OrderReadRepository");
        Assert.Equal("Read", span.GetTagItem("arcanic.repository.kind"));
    }

    [Fact]
    public async Task AddTelemetry_GenericMethod_ExportsSpan()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();

        // Act
        var numbers = await orderReadRepository.SelectAsync(static order => order.Number, CancellationToken);

        // Assert
        Assert.Equal(["SO-1"], numbers);
        Assert.Single(_spans, static span => span.DisplayName == "Select OrderReadRepository");
    }

    [Fact]
    public async Task AddTelemetry_RepositoryInterfaces_ResolveTheGeneratedDecoratorOfTheScopesRepository()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await using var scope = provider.CreateAsyncScope();

        // Act
        var orderRepository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var fromUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IOrderRepository>();

        // Assert
        Assert.IsNotType<OrderRepository>(orderRepository);
        Assert.IsAssignableFrom<IRepository<Order, Guid>>(orderRepository);
        Assert.Same(orderRepository, fromUnitOfWork);
    }

    [Fact]
    public async Task AddTelemetry_SynchronousMethodsThroughTheDecorator_ReachTheRepositoryUntraced()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        var order = await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var orderRepository = unitOfWork.GetRepository<IOrderRepository>();
        var loaded = await orderRepository.GetByIdAsync(order.Id, CancellationToken);

        // Act
        orderRepository.Update(loaded!);
        orderRepository.Remove(loaded!);
        await unitOfWork.SaveChangesAsync(CancellationToken);

        // Assert
        Assert.False(await unitOfWork.GetRepository<IOrderReadRepository>().ExistsAsync(order.Id, CancellationToken));
        Assert.DoesNotContain(RepositorySpanNames(), static name => name.StartsWith("Update ", StringComparison.Ordinal) || name.StartsWith("Remove ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutAddTelemetry_TheDecoratorForwardsCallsUntraced()
    {
        // Arrange: the decorators are generated at compile time, so they're there with or without AddTelemetry.
        await using var provider = await BuildProviderAsync(static _ => { });
        await PlaceOrderAsync(provider, "SO-1");
        await using var scope = provider.CreateAsyncScope();

        // Act
        var orderRepository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var order = await orderRepository.GetByNumberAsync("SO-1", CancellationToken);

        // Assert
        Assert.IsNotType<OrderRepository>(orderRepository);
        Assert.Equal("SO-1", order.Number);
        Assert.Empty(RepositorySpanNames());
    }

    [Fact]
    public async Task AddTelemetry_CalledTwice_ExportsEachSpanOnce()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry().AddTelemetry());

        // Act
        await PlaceOrderAsync(provider, "SO-1");

        // Assert
        Assert.Equal(["SaveChanges OrdersDbContext"], RepositorySpanNames());
    }

    [Fact]
    public async Task AddTelemetry_ByDefault_RecordsExceptionMessages()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry());
        await PlaceOrderAsync(provider, "SO-1");

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => PlaceOrderAsync(provider, "SO-1"));

        // Assert
        var span = _spans.Last(static span => span.DisplayName == "SaveChanges OrdersDbContext");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(exception.Message, span.StatusDescription);
    }

    [Fact]
    public async Task AddTelemetry_WithExceptionMessagesDisabled_LeavesMessagesOutOfSpans()
    {
        // Arrange
        await using var provider = await BuildProviderAsync(static repositories => repositories.AddTelemetry(static options => options.RecordExceptionMessages = false));
        await PlaceOrderAsync(provider, "SO-1");

        // Act
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => PlaceOrderAsync(provider, "SO-1"));

        // Assert
        var span = _spans.Last(static span => span.DisplayName == "SaveChanges OrdersDbContext");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Null(span.StatusDescription);

        var exceptionEvent = Assert.Single(span.Events, static e => e.Name == "exception");
        Assert.DoesNotContain(exceptionEvent.Tags, static tag => tag.Key == "exception.message");
        // The inner SQLite exception names the duplicate key's columns: the data this option keeps out.
        Assert.DoesNotContain(exceptionEvent.Tags, tag => (tag.Value as string ?? string.Empty).Contains(exception.InnerException!.Message, StringComparison.Ordinal));
    }

    // AddTelemetry sets this process-wide; restore the default for the other tests.
    public void Dispose()
    {
        RepositoryTelemetry.RecordExceptionMessages = true;
        _connection.Dispose();
    }

    private async Task<ServiceProvider> BuildProviderAsync(Action<IArcanicRepositoryBuilder> configureRepositories)
    {
        var services = new ServiceCollection();
        services.AddDbContext<OrdersDbContext>(options => options.UseSqlite(_connection));
        configureRepositories(services.AddArcanicRepository<OrdersDbContext>().AddRepositoriesFromAssemblyContaining<OrdersDbContext>());

        // The application's own OpenTelemetry setup: providers and exporters only, nothing repository-specific.
        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.SetSampler(new AlwaysOnSampler()).AddInMemoryExporter(_spans))
            .WithMetrics(metrics => metrics.AddInMemoryExporter(_metrics, static reader =>
                reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = Timeout.Infinite));

        var provider = services.BuildServiceProvider();

        // Without a host, nothing starts the providers: resolving them does.
        provider.GetRequiredService<TracerProvider>();
        provider.GetRequiredService<MeterProvider>();

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.EnsureCreatedAsync(CancellationToken);

        return provider;
    }

    private static async Task<Order> PlaceOrderAsync(ServiceProvider provider, string number)
    {
        await using var scope = provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var orderRepository = unitOfWork.GetRepository<IOrderRepository>();

        var order = new Order(number);
        await orderRepository.AddAsync(order, CancellationToken);
        await unitOfWork.SaveChangesAsync(CancellationToken);
        return order;
    }

    private static async Task ReadOrderAsync(ServiceProvider provider, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        var orderReadRepository = scope.ServiceProvider.GetRequiredService<IUnitOfWork>().GetRepository<IOrderReadRepository>();

        Assert.NotNull(await orderReadRepository.GetByIdAsync(id, CancellationToken));
    }

    private List<string> RepositorySpanNames()
    {
        lock (_spans)
        {
            return _spans
                .Where(static span => span.Source.Name == ArcanicRepositoryDiagnostics.ActivitySourceName)
                .Select(static span => span.DisplayName)
                .ToList();
        }
    }

    private static bool HasTag(MetricPoint point, string key, object? value)
    {
        foreach (var tag in point.Tags)
        {
            if (tag.Key == key && Equals(tag.Value, value))
            {
                return true;
            }
        }

        return false;
    }

    private List<MetricPoint> ExportedPoints(ServiceProvider provider, string metricName)
    {
        provider.GetRequiredService<MeterProvider>().ForceFlush();

        var points = new List<MetricPoint>();
        foreach (var metric in _metrics.Where(metric => metric.Name == metricName))
        {
            foreach (ref readonly var point in metric.GetMetricPoints())
            {
                points.Add(point);
            }
        }

        return points;
    }
}
