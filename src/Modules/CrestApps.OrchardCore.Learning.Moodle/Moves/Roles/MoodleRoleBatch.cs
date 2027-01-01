using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// What is looked up once for a batch of role assignments.
/// </summary>
/// <param name="Roles">The roles of the source.</param>
/// <param name="Entries">What earlier runs wrote down about the assignments.</param>
/// <param name="Courses">The courses here, by their id in Moodle.</param>
internal sealed record MoodleRoleBatch(
    MoodleRoles Roles,
    IReadOnlyDictionary<string, ImportLedgerEntry> Entries,
    IReadOnlyDictionary<string, RecordRef> Courses)
{
    /// <summary>
    /// Gets the people whose role on the site is planned, as one person may teach several courses.
    /// </summary>
    public HashSet<string> WithSiteRole { get; } = new(StringComparer.Ordinal);
}
