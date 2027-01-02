namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A question of a Moodle question bank, in its latest version.
/// </summary>
public sealed class MoodleQuestion
{
    /// <summary>Gets or sets the question id of the version.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the question bank entry id, the same for every version.</summary>
    public string BankEntryId { get; set; }

    /// <summary>Gets or sets the category id.</summary>
    public string CategoryId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the question type, such as <c>multichoice</c>, <c>truefalse</c> or <c>essay</c>.</summary>
    public string Type { get; set; }

    /// <summary>Gets or sets the question text, in HTML.</summary>
    public string Text { get; set; }

    /// <summary>Gets or sets the general feedback, in HTML.</summary>
    public string GeneralFeedback { get; set; }

    /// <summary>Gets or sets the default mark.</summary>
    public decimal DefaultMark { get; set; } = 1;

    /// <summary>Gets or sets the answers, in order.</summary>
    public IList<MoodleAnswer> Answers { get; set; } = [];

    /// <summary>Gets or sets the type's options, by element name (<c>single</c>, <c>shuffleanswers</c>, <c>usecase</c>, <c>graderinfo</c>...).</summary>
    public IDictionary<string, string> Options { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets or sets the pairs of a matching question; an empty question text marks a distractor.</summary>
    public IList<(string Question, string Answer)> Matches { get; set; } = [];

    /// <summary>
    /// Gets or sets the ids of <see cref="Matches"/>, in the same order. The attempts of a quiz name a pair by its id.
    /// </summary>
    public IList<string> MatchIds { get; set; } = [];

    /// <summary>Gets or sets the tolerance of each numerical answer, by answer id.</summary>
    public IDictionary<string, decimal> Tolerances { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);

    /// <summary>
    /// Gets an option, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The element name.</param>
    /// <returns>The value.</returns>
    public string Option(string name)
        => Options.TryGetValue(name, out var value) ? value : null;
}
