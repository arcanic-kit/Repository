using Dapper;

namespace Arcanic.Repository.Configuration;

/// <summary>
/// Configures Dapper for the repositories, in <c>UseDapper(...)</c>.
/// </summary>
/// <remarks>
/// Dapper's settings are process-wide: what this configures applies to every Dapper call of the application, not to
/// its repositories only.
/// </remarks>
public sealed class DapperConfiguration
{
    private readonly List<Action> _registrations = [];

    /// <summary>
    /// Has Dapper read and write <typeparamref name="T"/> through <paramref name="handler"/>, for a type the database
    /// stores in its own format, such as a <see cref="Guid"/> stored as text.
    /// </summary>
    /// <remarks>
    /// Dapper maps the common types (<see cref="Guid"/>, <see cref="DateTime"/>, <see cref="decimal"/>…) itself and would
    /// never ask a handler for them, so their built-in mapping is removed first.
    /// </remarks>
    /// <typeparam name="T">The type the handler maps.</typeparam>
    /// <param name="handler">The handler.</param>
    public void AddTypeHandler<T>(SqlMapper.TypeHandler<T> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        _registrations.Add(() =>
        {
            SqlMapper.RemoveTypeMap(typeof(T));
            SqlMapper.AddTypeHandler(handler);
        });
    }

    internal void Apply()
    {
        foreach (var register in _registrations)
        {
            register();
        }
    }
}
