namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The types the list of appearance customizations is filtered by.
/// </summary>
public enum ThemeDesignItemType
{
    /// <summary>
    /// A front-end shape template.
    /// </summary>
    SiteTemplate,

    /// <summary>
    /// An admin shape template.
    /// </summary>
    AdminTemplate,

    /// <summary>
    /// A stylesheet kept as a site resource.
    /// </summary>
    Stylesheet,

    /// <summary>
    /// A script kept as a site resource.
    /// </summary>
    Script,
}
