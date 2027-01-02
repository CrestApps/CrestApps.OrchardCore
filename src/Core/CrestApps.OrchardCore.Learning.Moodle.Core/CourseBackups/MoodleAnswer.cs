namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// An answer of a Moodle question.
/// </summary>
public sealed class MoodleAnswer
{
    /// <summary>Gets or sets the answer id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the text, in HTML or plain text by its format.</summary>
    public string Text { get; set; }

    /// <summary>Gets or sets the share of the mark it is worth, from -1 to 1.</summary>
    public decimal Fraction { get; set; }

    /// <summary>Gets or sets the feedback, in HTML.</summary>
    public string Feedback { get; set; }
}
