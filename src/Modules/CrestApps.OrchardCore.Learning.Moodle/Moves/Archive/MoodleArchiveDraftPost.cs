using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// One text of a <see cref="MoodleArchiveDraft"/>, as Moodle has it.
/// </summary>
/// <param name="Id">Its id.</param>
/// <param name="Text">The text.</param>
/// <param name="Format">The number Moodle has for its format.</param>
/// <param name="WrittenUtc">When it was written.</param>
internal sealed record MoodleArchiveDraftPost(string Id, string Text, string Format, DateTime? WrittenUtc)
{
    /// <summary>
    /// Gets the person who wrote it, or <see langword="null"/> when it is part of the course.
    /// </summary>
    public string PersonId { get; init; }

    /// <summary>
    /// Gets the post it answers.
    /// </summary>
    public string ParentId { get; init; }

    /// <summary>
    /// Gets its title.
    /// </summary>
    public string Title { get; init; }

    /// <summary>
    /// Gets the rows of its files.
    /// </summary>
    public IReadOnlyList<MoodleRecord> Files { get; init; } = [];

    /// <summary>
    /// Gets the row it is from, when the ledger lists it on its own.
    /// </summary>
    public MoodleRecord Row { get; init; }
}
