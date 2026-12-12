namespace Arcanic.Repository.EntityFrameworkCore.Internal;

/// <summary>
/// Messages of the trimming annotations, shown to applications that publish trimmed or with Native AOT.
/// </summary>
internal static class TrimmingMessages
{
    public const string Scanning =
        "Assembly scanning finds repository classes through reflection, so the trimmer can't tell which classes are used.";
}
