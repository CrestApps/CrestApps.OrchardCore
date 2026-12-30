namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// The value of a parameter, already written for each kind of file. A text has no form for a stylesheet.
/// </summary>
/// <param name="Markup">What goes in a template: no HTML, Liquid or quote in it does anything.</param>
/// <param name="Css">What goes in a stylesheet, or <see langword="null"/> when it can't.</param>
internal readonly record struct StarterDesignValue(string Markup, string Css)
{
    /// <summary>
    /// Gets whether there is nothing to show.
    /// </summary>
    public bool IsEmpty => string.IsNullOrEmpty(Markup);
}
