using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// A file of Moodle that is looked for here.
/// </summary>
/// <param name="File">The file.</param>
/// <param name="IsExpected">Whether the import brings it, so it is missing when it is not found.</param>
/// <param name="IsPackage">Whether it is a package, or a part of one, and not in the media library.</param>
internal sealed record MoodleExpectedFile(MoodleFile File, bool IsExpected, bool IsPackage = false);
