using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Repository.Internal;

/// <summary>
/// Records, in the service collection, the session the unit of work saves through and the read repositories'
/// connection, and resolves <see cref="IDbSession"/> from them.
/// </summary>
/// <remarks>
/// An application has one session. A fallback session (<c>UseDapper(connectionFactory)</c>) is used only when no other
/// session is chosen, in any order: next to EF Core, its connection becomes the read connection instead.
/// </remarks>
internal sealed class DbSessionRegistration
{
    private Func<IServiceProvider, DbConnection>? _readConnectionFactory;

    private DbSessionRegistration()
    {
    }

    public Type? SessionType { get; private set; }

    public bool IsFallback { get; private set; }

    public Type? ReadConnectionType { get; private set; }

    // The registration of a service collection, added with the IDbSession it resolves on first use.
    public static DbSessionRegistration Of(IServiceCollection services)
    {
        var registration = services
            .Where(static descriptor => descriptor.ServiceType == typeof(DbSessionRegistration))
            .Select(static descriptor => descriptor.ImplementationInstance)
            .OfType<DbSessionRegistration>()
            .FirstOrDefault();

        if (registration is null)
        {
            registration = new DbSessionRegistration();
            services.AddSingleton(registration);
            services.AddScoped(registration.Resolve);
        }

        return registration;
    }

    public void UseSession(Type sessionType, bool isFallback)
    {
        if (SessionType is null || (IsFallback && !isFallback))
        {
            SessionType = sessionType;
            IsFallback = isFallback;
            return;
        }

        // The same session again, or a fallback next to a chosen session: nothing changes.
        if (SessionType == sessionType || (isFallback && !IsFallback))
        {
            return;
        }

        throw new InvalidOperationException(
            $"The unit of work already saves through '{SessionType}', so it can't also use '{sessionType}': an application has one database session. To mix EF Core and Dapper repositories, call UseEntityFrameworkCore<TDbContext>() and UseDapper(...): Dapper repositories run on the DbContext's connection and save with its changes.");
    }

    public void UseReadConnection(Type connectionType, Func<IServiceProvider, DbConnection> connectionFactory)
    {
        if (ReadConnectionType is null)
        {
            ReadConnectionType = connectionType;
            _readConnectionFactory = connectionFactory;
            return;
        }

        if (ReadConnectionType != connectionType)
        {
            throw new InvalidOperationException(
                $"The Dapper repositories already connect with '{ReadConnectionType}', so they can't also use '{connectionType}'. Call UseDapper(connectionFactory) once.");
        }
    }

    private IDbSession Resolve(IServiceProvider services)
    {
        if (SessionType is null)
        {
            throw new InvalidOperationException(
                "No database session is registered for the unit of work. Call UseEntityFrameworkCore<TDbContext>() (package Arcanic.Repository.EntityFrameworkCore) or UseDapper(...) (package Arcanic.Repository.Dapper) on the builder returned by AddArcanicRepository().");
        }

        var session = (IDbSession)services.GetRequiredService(SessionType);

        // Next to another session, the read repositories get the read connection; a fallback session already runs on it.
        return _readConnectionFactory is { } readConnectionFactory && !IsFallback
            ? new ReadConnectionDbSession(session, () => readConnectionFactory(services))
            : session;
    }
}
