using System.ComponentModel;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Infrastructure for the tracing decorators the source generator of <c>Arcanic.Repository.OpenTelemetry</c> writes into
/// the project that holds the repositories. Not meant to be called from application code.
/// </summary>
/// <remarks>
/// The generated code calls these members and the OpenTelemetry package depends on the exact version of this package
/// it was built with, so they can change in any release.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RepositoryInstrumentation
{
    /// <summary>
    /// <see langword="true"/> when a trace listener or a listener of the operation duration histogram is subscribed,
    /// so a repository call must go through <see cref="StartOperation"/>. Otherwise the decorator forwards it as it is.
    /// </summary>
    public static bool IsEnabled => RepositoryTelemetry.IsOperationEnabled;

    /// <summary>
    /// Starts a repository operation: its span, named after the method and the repository (<c>GetByIdAsync</c> of
    /// <c>ProductRepository</c> becomes <c>GetById ProductRepository</c>), becomes <see cref="System.Diagnostics.Activity.Current"/>
    /// until <see cref="RepositoryOperation.Complete"/> ends it and records its duration.
    /// </summary>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="aggregateType">The aggregate root.</param>
    /// <param name="isReadRepository">Whether the repository is the read side (an <c>EfCoreReadRepository</c>).</param>
    /// <param name="method">The repository method, which names the operation once its <c>Async</c> suffix is removed.</param>
    /// <param name="cancellationToken">The token the operation runs with. A cancellation through it is not an error.</param>
    public static RepositoryOperation StartOperation(
        Type repositoryType,
        Type aggregateType,
        bool isReadRepository,
        string method,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repositoryType);
        ArgumentNullException.ThrowIfNull(aggregateType);
        ArgumentNullException.ThrowIfNull(method);

        var kind = isReadRepository ? RepositoryKind.Read : RepositoryKind.Write;
        return new RepositoryOperation(RepositoryTelemetry.StartOperation(method, kind, repositoryType, aggregateType), cancellationToken);
    }

    /// <summary>
    /// Registers the decorator that wraps <paramref name="repositoryType"/> when it's resolved as
    /// <paramref name="serviceType"/>. The generated code calls it from a module initializer.
    /// </summary>
    /// <param name="serviceType">The repository interface.</param>
    /// <param name="repositoryType">The repository class.</param>
    /// <param name="decorate">Wraps an instance of <paramref name="repositoryType"/> in an object implementing <paramref name="serviceType"/>.</param>
    public static void RegisterDecorator(Type serviceType, Type repositoryType, Func<object, object> decorate)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        ArgumentNullException.ThrowIfNull(repositoryType);
        ArgumentNullException.ThrowIfNull(decorate);

        RepositoryDecorators.Register(serviceType, repositoryType, decorate);
    }
}

/// <summary>
/// A repository operation in progress, from <see cref="RepositoryInstrumentation.StartOperation"/>. Not meant to be used
/// from application code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct RepositoryOperation
{
    private readonly RepositoryTelemetry.OperationScope _scope;
    private readonly CancellationToken _cancellationToken;

    internal RepositoryOperation(RepositoryTelemetry.OperationScope scope, CancellationToken cancellationToken)
    {
        _scope = scope;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Ends the span and records the duration. An <paramref name="exception"/> marks both as failed, unless it's the
    /// cancellation the operation's token requested.
    /// </summary>
    /// <param name="exception">The exception the operation threw, if any.</param>
    public void Complete(Exception? exception = null) => _scope.Complete(exception, _cancellationToken);
}
