namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template that wraps the output of another one, such as the element around a widget.
/// </summary>
public sealed class ThemeRenderedWrapper
{
    /// <summary>
    /// Gets or sets the name a template must take to replace it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where it comes from, as <see cref="ThemeRenderedTemplate.Source"/>.
    /// </summary>
    public string Source { get; set; }
}
