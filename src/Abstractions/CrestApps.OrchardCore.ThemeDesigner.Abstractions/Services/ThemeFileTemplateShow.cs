namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Which template files to list.
/// </summary>
public enum ThemeFileTemplateShow
{
    /// <summary>
    /// Every file.
    /// </summary>
    All,

    /// <summary>
    /// The files written in Liquid, which a template can start from.
    /// </summary>
    Liquid,

    /// <summary>
    /// The files a live template or one of the draft takes the place of.
    /// </summary>
    Customized,

    /// <summary>
    /// The files that changed since the live template was started from them.
    /// </summary>
    Changed,
}
