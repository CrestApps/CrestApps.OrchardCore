namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// One question of a move, such as which role here a role of Moodle becomes.
/// </summary>
public sealed class MoodleMappingQuestion
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMappingQuestion"/> class.
    /// </summary>
    /// <param name="key">The key its answer is saved under. It is made of Moodle's ids, so it stays the same in later backups.</param>
    /// <param name="title">What is asked about, such as the name of the role in Moodle.</param>
    public MoodleMappingQuestion(string key, string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        Key = key;
        Title = title;
    }

    /// <summary>
    /// Gets the key its answer is saved under.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets what is asked about.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets a few more words, such as the short name in Moodle.
    /// </summary>
    public string Detail { get; init; }

    /// <summary>
    /// Gets how many records the answer is about, or <see langword="null"/> when a number says nothing.
    /// </summary>
    public long? Count { get; init; }

    /// <summary>
    /// Gets what a person may answer.
    /// </summary>
    public IReadOnlyList<MoodleMappingOption> Options { get; init; } = [];

    /// <summary>
    /// Gets the answer that is proposed. A question without one has to be answered before a run that writes.
    /// </summary>
    public string Suggestion { get; init; }

    /// <summary>
    /// Finds an option.
    /// </summary>
    /// <param name="value">The answer.</param>
    /// <returns>The option, or <see langword="null"/> when it can't be chosen.</returns>
    public MoodleMappingOption FindOption(string value)
        => Options.FirstOrDefault(option => string.Equals(option.Value, value, StringComparison.Ordinal));
}
