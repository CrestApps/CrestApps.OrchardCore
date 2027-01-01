namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Answers to the questions of a move, by the key of the question.
/// </summary>
public sealed class MoodleAnswers
{
    /// <summary>
    /// Gets or sets the answers.
    /// </summary>
    public IDictionary<string, string> Values { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets an answer.
    /// </summary>
    /// <param name="key">The key of the question.</param>
    /// <param name="fallback">What is returned when there is no answer.</param>
    /// <returns>The answer.</returns>
    public string Get(string key, string fallback = null)
        => Values.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value) ? value : fallback;

    /// <summary>
    /// Gets whether a question has one answer.
    /// </summary>
    /// <param name="key">The key of the question.</param>
    /// <param name="value">The answer.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool Is(string key, string value)
        => string.Equals(Get(key), value, StringComparison.Ordinal);
}
