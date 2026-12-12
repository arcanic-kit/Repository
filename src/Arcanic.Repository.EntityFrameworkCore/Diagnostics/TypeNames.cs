namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// Type names as they appear in span names and attributes, the same for repositories, aggregates and contexts.
/// </summary>
/// <remarks>A copy of Arcanic.Mediator's and Arcanic.Endpoints' <c>TypeNames</c>: keep them in sync (see <see cref="RepositoryTelemetry"/>).</remarks>
internal static class TypeNames
{
    /// <summary>
    /// The type name without generic arity, for span names: <c>CachedRepository`1</c> becomes <c>CachedRepository</c>.
    /// </summary>
    public static string GetDisplayName(Type type)
    {
        var tick = type.Name.IndexOf('`');

        return tick >= 0 ? type.Name[..tick] : type.Name;
    }

    /// <summary>
    /// The full type name, for attributes. For a closed generic, that of its definition
    /// (<c>Namespace.CachedRepository`1</c>): the closed name embeds assembly-qualified type arguments.
    /// </summary>
    public static string GetFullName(Type type) =>
        (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name;
}
