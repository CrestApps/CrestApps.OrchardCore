using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// An item of the archive that is to be written.
/// </summary>
/// <param name="Draft">What is in it.</param>
/// <param name="CourseId">The course here.</param>
/// <param name="ActivityTitle">The name of the activity.</param>
/// <param name="People">The users here by the id of the person in Moodle.</param>
internal sealed record MoodleArchiveWork(
    MoodleArchiveDraft Draft,
    string CourseId,
    string ActivityTitle,
    IReadOnlyDictionary<string, RecordRef> People)
{
    /// <summary>
    /// Finds the user who wrote a text.
    /// </summary>
    /// <param name="post">The text.</param>
    /// <returns>The user, or <see langword="null"/>.</returns>
    public string FindUser(MoodleArchiveDraftPost post)
        => People.GetValueOrDefault(post.PersonId ?? string.Empty).Id;
}
