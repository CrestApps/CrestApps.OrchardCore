using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Says which files of a course backup should be here.
/// </summary>
internal static class MoodleCourseFiles
{
    private static readonly string[] _pictures = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    /// <summary>
    /// Gets whether a file is counted. Pictures and drafts of people are no files of the course, and what Moodle extracted
    /// of a SCORM package is a copy of what is in the package.
    /// </summary>
    public static bool IsCounted(MoodleFile file)
        => file is { Component: not "user", FileName: not ("" or "." or null), FileSize: > 0 } && file is not { Component: "mod_scorm", FileArea: "content" };

    public static IReadOnlyList<MoodleExpectedFile> OfCourse(MoodleBackup backup)
    {
        var files = backup.Files.Values.Where(file => file.Component == "course" && file.FileArea is "summary" or "overviewfiles" && IsCounted(file) && (string.IsNullOrEmpty(backup.Course?.ContextId) || file.ContextId == backup.Course.ContextId)).ToList();
        var cover = files.FirstOrDefault(file => file.FileArea == "overviewfiles" && _pictures.Contains(Path.GetExtension(file.FileName), StringComparer.OrdinalIgnoreCase));

        return [.. files.Select(file => new MoodleExpectedFile(file, file == cover || (file.FileArea == "summary" && IsIn(file, backup.Course?.Summary))))];
    }

    public static IReadOnlyList<MoodleExpectedFile> OfActivity(MoodleBackup backup, MoodleActivity activity, bool isMoved)
    {
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        var packages = new HashSet<string>(StringComparer.Ordinal);

        switch (activity.ModuleName)
        {
            case "scorm":
                packages.UnionWith(activity.Files.Where(file => file is { Component: "mod_scorm", FileArea: "package" }).Take(1).Select(file => file.Id));

                break;

            case "imscp":
                packages.UnionWith(MoodleCourseRows.ImsFiles(backup, activity).Select(file => file.Id));

                break;

            case "resource":
                wanted.UnionWith(activity.Files.Where(file => file is { Component: "mod_resource", FileArea: "content" }).Select(file => file.Id));

                break;
        }

        wanted.UnionWith(activity.Files.Where(file => file.Component == "mod_" + activity.ModuleName && file.FileArea is "intro" or "content" && (IsIn(file, activity.Get("intro")) || IsIn(file, activity.Get("content")))).Select(file => file.Id));

        return
        [
            .. activity.Files
                .Where(IsCounted)
                .DistinctBy(file => file.Id, StringComparer.Ordinal)
                .Select(file => new MoodleExpectedFile(file, isMoved && (packages.Contains(file.Id) || wanted.Contains(file.Id)), packages.Contains(file.Id))),
        ];
    }

    /// <summary>
    /// Gets whether the package was made here of the files Moodle had extracted.
    /// </summary>
    public static bool IsExtractedPackage(MoodleBackup backup, MoodleActivity activity)
        => activity?.ModuleName == "imscp" && MoodleCourseRows.ImsFiles(backup, activity) is [{ FileArea: "content" }, ..];

    private static bool IsIn(MoodleFile file, string html)
        => !string.IsNullOrEmpty(html) && MoodleFiles.Names(html, file);
}
