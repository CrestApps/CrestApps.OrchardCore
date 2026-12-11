namespace CrestApps.OrchardCore.Surveys.Core.Translations;

/// <summary>
/// The texts of a survey's draft in one culture (<see cref="SurveyTranslationEditor.Read"/>).
/// </summary>
public sealed class SurveyTranslationSheet
{
    /// <summary>
    /// Gets or sets the culture.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets when the draft the texts were read from last changed, which a save checks.
    /// </summary>
    public DateTime? DraftModifiedUtc { get; set; }

    /// <summary>
    /// Gets the texts, in the order of the draft.
    /// </summary>
    public List<SurveyTranslationSheetEntry> Entries { get; } = [];

    /// <summary>
    /// Gets or sets how many texts have a current translation.
    /// </summary>
    public int Translated { get; set; }

    /// <summary>
    /// Gets or sets how many translations are out of date: their original changed since.
    /// </summary>
    public int Outdated { get; set; }

    /// <summary>
    /// Gets or sets how many translations nothing tells are current, to be checked once.
    /// </summary>
    public int Unchecked { get; set; }
}
