using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Arcanic.Repository.Abstractions;

namespace Arcanic.Repository.Internal;

/// <summary>
/// Finds the repository classes of an assembly.
/// </summary>
internal static class RepositoryAssemblyScanner
{
    /// <summary>
    /// Finds the concrete, non-generic classes that implement <see cref="IRepository{TAggregate, TId}"/>, with the interfaces each is registered as.
    /// </summary>
    /// <param name="assembly">The assembly to scan.</param>
    /// <param name="includeInternalTypes">Whether internal classes are included in addition to public ones.</param>
    /// <returns>The repositories found.</returns>
    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    public static IEnumerable<(Type RepositoryType, Type[] ServiceTypes)> Scan(Assembly assembly, bool includeInternalTypes)
    {
        foreach (var type in GetLoadableTypes(assembly))
        {
            if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition || !IsVisible(type, includeInternalTypes))
            {
                continue;
            }

            var serviceTypes = RepositoryInterfaces.Of(type);

            if (serviceTypes.Length > 0)
            {
                yield return (type, serviceTypes);
            }
        }
    }

    private static bool IsVisible(Type type, bool includeInternalTypes)
    {
        if (type.IsVisible)
        {
            return true;
        }

        if (!includeInternalTypes)
        {
            return false;
        }

        // Internal top-level classes, and classes nested (as public or internal) in such classes.
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            var accessible = current.IsNested
                ? current.IsNestedPublic || current.IsNestedAssembly || current.IsNestedFamORAssem
                : current.IsPublic || current.IsNotPublic;

            if (!accessible)
            {
                return false;
            }
        }

        return true;
    }

    [RequiresUnreferencedCode(TrimmingMessages.Scanning)]
    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null)!;
        }
    }
}
