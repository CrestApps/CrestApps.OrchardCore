namespace CrestApps.OrchardCore.Surveys.Models;

/// <summary>
/// What the answers page shows a person who reads someone else's response: what they are reading, and where they came from.
/// </summary>
public sealed class SurveyResponseReading
{
    /// <summary>
    /// Gets or sets what the answers are, in the reader's language, such as "What your manager answered about Forklift
    /// basics".
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the page that leads back to the record the answers are about, as a site-relative URL that starts with
    /// <c>~/</c>. Empty shows no way back.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the text of the link to <see cref="ReturnUrl"/>.
    /// </summary>
    public string ReturnText { get; set; }
}
