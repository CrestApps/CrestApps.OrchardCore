namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Where on a previewed page the output of a template went.
/// </summary>
public enum ThemeRenderedPlace
{
    /// <summary>
    /// In the page's body, or around it. The body's markup marks it.
    /// </summary>
    Body,

    /// <summary>
    /// In the page's head.
    /// </summary>
    Head,

    /// <summary>
    /// Inside an attribute, the page's title, a script, a style, a comment or an SVG drawing, where nothing can mark it.
    /// </summary>
    Value,

    /// <summary>
    /// Nowhere: the template was used and wrote nothing.
    /// </summary>
    Nothing,
}
