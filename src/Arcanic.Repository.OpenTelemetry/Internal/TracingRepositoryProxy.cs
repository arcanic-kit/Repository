using System.Diagnostics;
using System.Reflection;
using Arcanic.Repository.Diagnostics;

namespace Arcanic.Repository.OpenTelemetry.Internal;

/// <summary>
/// Implements a repository interface by forwarding every call to the repository, and runs every asynchronous method
/// (returning <see cref="Task"/> or <see cref="Task{TResult}"/>) inside a span named after the method and the repository
/// (<c>ListAsync</c> of <c>ProductReadRepository</c> becomes <c>List ProductReadRepository</c>), with its duration recorded.
/// </summary>
/// <remarks>
/// <para>
/// Not traced: synchronous methods (<c>Update</c>, <c>Remove</c>), <c>AddAsync</c> (both only stage changes in
/// memory), and methods returning a <see cref="ValueTask"/>. When no telemetry listens, calls are only forwarded.
/// </para>
/// <para>
/// The span is <see cref="Activity.Current"/> while the repository's method runs, so the database spans it causes
/// become its children; the caller's current activity is restored as soon as the method returns its task. The task
/// returned is the repository's own: the span ends in a continuation that runs before the caller's.
/// </para>
/// <para>
/// Calls reach the repository through a delegate compiled once per method (<see cref="RepositoryMethod"/>), not
/// through <c>MethodInfo.Invoke</c>. <see cref="DispatchProxy"/> itself still hands every call
/// its arguments as an <see cref="object"/> array.
/// </para>
/// <para>
/// <see cref="DispatchProxy"/> requires a class that isn't sealed, with a public parameterless constructor.
/// </para>
/// </remarks>
internal class TracingRepositoryProxy : DispatchProxy
{
    private object _repository = null!;
    private RepositoryInfo _info = null!;

    internal void Initialize(object repository, RepositoryInfo info)
    {
        _repository = repository;
        _info = info;
    }

    /// <inheritdoc />
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        var method = RepositoryMethod.Of(targetMethod);

        if (!RepositoryTelemetry.IsOperationEnabled || !method.IsTraced)
        {
            return method.Invoke(_repository, args);
        }

        var cancellationToken = FindCancellationToken(args);
        var callerActivity = Activity.Current;
        var scope = RepositoryTelemetry.StartOperation(targetMethod.Name, _info.Kind, _repository.GetType(), _info.AggregateType);

        // While the repository runs this call, its built-in reads leave the tracing to this proxy.
        var previousRepository = RepositoryTelemetry.TracedRepository;
        RepositoryTelemetry.TracedRepository = _repository;

        object? result;
        try
        {
            result = method.Invoke(_repository, args);
        }
        catch (Exception exception)
        {
            scope.Complete(exception, cancellationToken);
            throw;
        }
        finally
        {
            RepositoryTelemetry.TracedRepository = previousRepository;

            // The method's async state machine captured the span as current; the caller gets its own activity back.
            Activity.Current = callerActivity;
        }

        if (result is not Task task)
        {
            scope.Complete(exception: null, cancellationToken);
            return result;
        }

        task.ContinueWith(
            static (completed, state) =>
            {
                var (scope, cancellationToken) = ((RepositoryTelemetry.OperationScope, CancellationToken))state!;
                scope.Complete(ExceptionOf(completed), cancellationToken);
            },
            (scope, cancellationToken),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        return task;
    }

    private static CancellationToken FindCancellationToken(object?[]? args)
    {
        if (args is not null)
        {
            foreach (var arg in args)
            {
                if (arg is CancellationToken cancellationToken)
                {
                    return cancellationToken;
                }
            }
        }

        return CancellationToken.None;
    }

    private static Exception? ExceptionOf(Task completed) =>
        completed switch
        {
            { IsFaulted: true, Exception: { InnerExceptions.Count: 1 } aggregate } => aggregate.InnerExceptions[0],
            { IsFaulted: true } => completed.Exception,
            { IsCanceled: true } => new TaskCanceledException(completed),
            _ => null,
        };
}
