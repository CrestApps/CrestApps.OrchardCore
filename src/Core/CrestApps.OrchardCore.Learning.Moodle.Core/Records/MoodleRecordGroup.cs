namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Rows of a table that belong together.
/// </summary>
/// <param name="Key">What they have in common.</param>
/// <param name="Records">The rows. There is at least one.</param>
/// <param name="Children">The rows of other tables that belong to them.</param>
public sealed record MoodleRecordGroup(string Key, IReadOnlyList<MoodleRecord> Records, IReadOnlyList<MoodleRecord> Children);
