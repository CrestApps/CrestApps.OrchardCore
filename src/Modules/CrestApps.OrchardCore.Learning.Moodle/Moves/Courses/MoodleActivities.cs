using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// The activities of a source, by their course module id.
/// </summary>
internal static class MoodleActivities
{
    /// <summary>
    /// Reads them, once for a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The activities.</returns>
    public static Task<Dictionary<string, MoodleActivityInfo>> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("activities", async source =>
        {
            var activities = new Dictionary<string, MoodleActivityInfo>(StringComparer.Ordinal);

            await foreach (var module in source.ReadAsync(MoodleTables.CourseModules))
            {
                activities.TryAdd(module.Id, new MoodleActivityInfo(module.Get("course"), module.Get("modulename"), module.Get("name"), module.Get("visible") == "0"));
            }

            return activities;
        });
}
