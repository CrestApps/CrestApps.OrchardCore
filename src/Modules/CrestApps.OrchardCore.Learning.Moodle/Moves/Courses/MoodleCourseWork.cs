using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// A course to import.
/// </summary>
/// <param name="Backup">The backup, as it is read.</param>
/// <param name="Rows">What the import makes of it.</param>
/// <param name="CategoryId">The category the course goes in.</param>
/// <param name="Kept">Where the course and the items come from that the import leaves as they are.</param>
internal sealed record MoodleCourseWork(MoodleBackup Backup, IReadOnlyList<MoodleCourseRow> Rows, string CategoryId, IReadOnlyList<string> Kept);
