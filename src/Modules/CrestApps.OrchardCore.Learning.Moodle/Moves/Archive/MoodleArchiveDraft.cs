namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// What a reader found for one item of the archive.
/// </summary>
/// <param name="Kind">The kind of the activity.</param>
/// <param name="Title">The title.</param>
/// <param name="Posts">The texts in their order.</param>
internal sealed record MoodleArchiveDraft(string Kind, string Title, IReadOnlyList<MoodleArchiveDraftPost> Posts);
