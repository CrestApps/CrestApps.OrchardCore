namespace CrestApps.OrchardCore.Surveys.Core.Translations;

/// <summary>
/// One text of a <see cref="SurveyTranslationSheet"/>.
/// </summary>
public sealed class SurveyTranslationSheetEntry
{
    /// <summary>
    /// Gets or sets the key of the text, which a save gives back.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the group the text is shown in, such as a page.
    /// </summary>
    public string Group { get; set; }

    /// <summary>
    /// Gets or sets what the text is, such as a question's title.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the original text.
    /// </summary>
    public string Original { get; set; }

    /// <summary>
    /// Gets or sets the translation, or <see langword="null"/>.
    /// </summary>
    public string Translation { get; set; }

    /// <summary>
    /// Gets or sets whether the text is HTML.
    /// </summary>
    public bool IsHtml { get; set; }

    /// <summary>
    /// Gets or sets whether the translation is out of date: the original changed since.
    /// </summary>
    public bool Outdated { get; set; }

    /// <summary>
    /// Gets or sets whether nothing tells the translation is current.
    /// </summary>
    public bool Unchecked { get; set; }

    /// <summary>
    /// Gets whether the text has no translation.
    /// </summary>
    public bool Missing => string.IsNullOrWhiteSpace(Translation);
}
