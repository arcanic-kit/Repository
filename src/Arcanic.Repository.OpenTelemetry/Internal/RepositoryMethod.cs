using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace Arcanic.Repository.OpenTelemetry.Internal;

/// <summary>
/// A repository interface method as <see cref="TracingRepositoryProxy"/> calls it: a compiled delegate that calls the
/// method on the repository, and whether the call is traced. Built once per method, the first time it's called.
/// </summary>
/// <param name="Invoke">Calls the method on a repository with the proxy's arguments, as <c>MethodInfo.Invoke</c>
/// would, but without reflection: exceptions propagate unwrapped.</param>
/// <param name="IsTraced">Whether the call runs inside a span: asynchronous methods (returning a <see cref="Task"/>),
/// but <c>AddAsync</c>.</param>
internal sealed record RepositoryMethod(Func<object, object?[]?, object?> Invoke, bool IsTraced)
{
    private static readonly ConcurrentDictionary<MethodInfo, RepositoryMethod> Methods = new();

    /// <summary>
    /// The compiled form of <paramref name="method"/>, built on its first call.
    /// </summary>
    public static RepositoryMethod Of(MethodInfo method) => Methods.GetOrAdd(method, Create);

    private static RepositoryMethod Create(MethodInfo method) => new(CompileInvoker(method), IsTracedMethod(method));

    // AddAsync only stages the aggregate (EF Core reaches the database there only for keys generated from a sequence).
    private static bool IsTracedMethod(MethodInfo method) =>
        typeof(Task).IsAssignableFrom(method.ReturnType)
        && !(method.Name == nameof(IRepository<AggregateRoot<int>, int>.AddAsync)
             && method.DeclaringType is { IsGenericType: true } declaringType
             && declaringType.GetGenericTypeDefinition() == typeof(IRepository<,>));

    // (repository, args) => (object)((TInterface)repository).Method((T0)args[0], (T1)args[1], ...)
    private static Func<object, object?[]?, object?> CompileInvoker(MethodInfo method)
    {
        var parameters = method.GetParameters();

        // A ref or out argument must be written back to the proxy's array, which only reflection does.
        if (method.DeclaringType is not { } declaringType || Array.Exists(parameters, static parameter => parameter.ParameterType.IsByRef))
        {
            return (repository, args) =>
                method.Invoke(repository, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null);
        }

        var repository = Expression.Parameter(typeof(object), "repository");
        var args = Expression.Parameter(typeof(object?[]), "args");

        var arguments = new Expression[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            arguments[i] = Expression.Convert(
                Expression.ArrayIndex(args, Expression.Constant(i)),
                parameters[i].ParameterType);
        }

        Expression call = Expression.Call(Expression.Convert(repository, declaringType), method, arguments);

        Expression body = method.ReturnType == typeof(void)
            ? Expression.Block(call, Expression.Constant(null, typeof(object)))
            : Expression.Convert(call, typeof(object));

        return Expression.Lambda<Func<object, object?[]?, object?>>(body, repository, args).Compile();
    }
}
