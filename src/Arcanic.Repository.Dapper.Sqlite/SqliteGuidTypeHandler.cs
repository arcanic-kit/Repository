using System.Data;
using Dapper;

namespace Arcanic.Repository;

/// <summary>
/// Has Dapper read and write a <see cref="Guid"/> as Entity Framework Core stores it in SQLite: uppercase text.
/// </summary>
/// <remarks>
/// <para>
/// Microsoft.Data.Sqlite sends a <see cref="Guid"/> parameter as a 16-byte BLOB, which never equals the text EF Core
/// wrote: without this handler, a Dapper query by a <see cref="Guid"/> key finds nothing. Use it when Dapper repositories
/// read tables EF Core created on SQLite; other databases have a native <see cref="Guid"/> type and need nothing.
/// </para>
/// <para>
/// <c>AddSqliteTypeHandlers()</c> and <c>UseDapperSqlite(...)</c> register it; on its own, register it with
/// <c>UseDapper(dapper =&gt; dapper.AddTypeHandler(new SqliteGuidTypeHandler()))</c>. Dapper's handlers are process-wide.
/// </para>
/// </remarks>
public sealed class SqliteGuidTypeHandler : SqlMapper.TypeHandler<Guid>
{
    /// <summary>
    /// Sends <paramref name="value"/> as uppercase text, as EF Core stores it.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="value">The <see cref="Guid"/>.</param>
    public override void SetValue(IDbDataParameter parameter, Guid value)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        parameter.DbType = DbType.String;
        parameter.Value = value.ToString().ToUpperInvariant();
    }

    /// <summary>
    /// Reads a <see cref="Guid"/> stored as text, in any case, or as a 16-byte BLOB.
    /// </summary>
    /// <param name="value">The column's value.</param>
    /// <returns>The <see cref="Guid"/>.</returns>
    /// <exception cref="FormatException">The text isn't a <see cref="Guid"/>.</exception>
    /// <exception cref="InvalidCastException">The value is neither text nor a BLOB.</exception>
    public override Guid Parse(object value) => value switch
    {
        Guid guid => guid,
        string text => Guid.Parse(text),
        byte[] bytes => new Guid(bytes),
        _ => throw new InvalidCastException($"A {value?.GetType().Name ?? "null"} value can't be read as a Guid: expected text or a 16-byte BLOB."),
    };
}
