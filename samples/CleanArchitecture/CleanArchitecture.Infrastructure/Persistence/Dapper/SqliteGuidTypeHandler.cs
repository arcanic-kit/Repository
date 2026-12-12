using System.Data;
using Dapper;

namespace CleanArchitecture.Infrastructure.Persistence.Dapper;

// EF Core stores a Guid in SQLite as uppercase TEXT, but Dapper would send a Guid parameter as a BLOB and could not read
// the TEXT back. This handler makes Dapper use EF Core's format.
internal sealed class SqliteGuidTypeHandler : SqlMapper.TypeHandler<Guid>
{
    private static readonly Lock Gate = new();
    private static bool _registered;

    // Dapper's type handlers are process-wide: registered once.
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            // Dapper maps Guid itself: without this, it would never ask the handler.
            SqlMapper.RemoveTypeMap(typeof(Guid));
            SqlMapper.RemoveTypeMap(typeof(Guid?));
            SqlMapper.AddTypeHandler(new SqliteGuidTypeHandler());
            _registered = true;
        }
    }

    public override void SetValue(IDbDataParameter parameter, Guid value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value.ToString().ToUpperInvariant();
    }

    public override Guid Parse(object value) => value switch
    {
        Guid guid => guid,
        byte[] bytes => new Guid(bytes),
        _ => Guid.Parse((string)value),
    };
}
