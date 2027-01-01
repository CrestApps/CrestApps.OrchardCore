using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// A course to import.
/// </summary>
/// <param name="Backup">The backup, as it is read.</param>
/// <param name="File">The file it is in.</param>
/// <param name="Rows">What the import makes of it.</param>
/// <param name="CategoryId">The category the course goes in.</param>
internal sealed record MoodleCourseWork(MoodleBackup Backup, MoodleSourceFile File, IReadOnlyList<MoodleCourseRow> Rows, string CategoryId);
