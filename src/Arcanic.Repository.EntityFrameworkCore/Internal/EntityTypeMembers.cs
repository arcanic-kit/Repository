using System.Diagnostics.CodeAnalysis;

namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// The members EF Core keeps on an entity type for trimming, as <c>DbContext.Set&lt;TEntity&gt;</c> requires them.
/// EF Core's own constant (<c>IEntityType.DynamicallyAccessedMemberTypes</c>) is not public, so it's repeated here.
/// </summary>
internal static class EntityTypeMembers
{
    public const DynamicallyAccessedMemberTypes Required =
        DynamicallyAccessedMemberTypes.PublicConstructors
        | DynamicallyAccessedMemberTypes.NonPublicConstructors
        | DynamicallyAccessedMemberTypes.PublicFields
        | DynamicallyAccessedMemberTypes.NonPublicFields
        | DynamicallyAccessedMemberTypes.PublicProperties
        | DynamicallyAccessedMemberTypes.NonPublicProperties
        | DynamicallyAccessedMemberTypes.Interfaces;
}
