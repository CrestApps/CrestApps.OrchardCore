using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The questions of a move with the answers a person gives on the page.
/// </summary>
public class MoodleQuestionnaire
{
    /// <summary>
    /// Gets or sets the source.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the questions and what was saved.
    /// </summary>
    public MoodleResolvedAnswers Resolved { get; set; }

    /// <summary>
    /// Gets or sets the answers as they were posted, by the key of the question, or <see langword="null"/> before.
    /// </summary>
    public IDictionary<string, string> Posted { get; set; }

    /// <summary>
    /// Gets or sets the keys of the questions whose answer was confirmed again.
    /// </summary>
    public ISet<string> Confirmed { get; set; } = new HashSet<string>(StringComparer.Ordinal);
}
