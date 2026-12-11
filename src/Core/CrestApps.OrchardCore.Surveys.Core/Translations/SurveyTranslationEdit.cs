namespace CrestApps.OrchardCore.Surveys.Core.Translations;

/// <summary>
/// A translated text to save (<see cref="SurveyTranslationEditor.SaveAsync"/>).
/// </summary>
public sealed class SurveyTranslationEdit
{
    /// <summary>
    /// Gets or sets the key of the text, as <see cref="SurveyTranslationEditor.Read"/> gives it.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the translation; an empty one removes the translation of its key.
    /// </summary>
    public string Translation { get; set; }

    /// <summary>
    /// Gets or sets whether the translator checked an unchanged translation against the current original.
    /// </summary>
    public bool Confirmed { get; set; }
}
