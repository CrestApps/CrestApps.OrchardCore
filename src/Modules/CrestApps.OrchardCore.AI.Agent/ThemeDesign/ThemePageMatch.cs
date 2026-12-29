namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// A part of a previewed page with the text that was looked for.
/// </summary>
internal sealed class ThemePageMatch
{
    /// <summary>
    /// Gets or sets the numbers of the templates that drew it, the innermost first.
    /// </summary>
    public IReadOnlyList<int> Templates { get; set; }

    /// <summary>
    /// Gets or sets the markup around the first one.
    /// </summary>
    public string Markup { get; set; }

    /// <summary>
    /// Gets or sets how often the same templates drew the text.
    /// </summary>
    public int Times { get; set; }
}
