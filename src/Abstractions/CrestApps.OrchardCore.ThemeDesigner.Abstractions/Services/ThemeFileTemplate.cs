using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template file of a theme or module, and what the site and a profile do to the shape it renders.
/// </summary>
public sealed class ThemeFileTemplate
{
    /// <summary>
    /// Gets or sets the identifier of the profile whose templates it is compared with.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets whether it is looked at for a front-end or an admin template.
    /// </summary>
    public ThemeDesignScope Scope { get; set; }

    /// <summary>
    /// Gets or sets where it was listed: the value of a <see cref="ThemeFileTemplatePlace"/>.
    /// </summary>
    public string Place { get; set; }

    /// <summary>
    /// Gets or sets the shape the file renders, which is the name of the template that replaces it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the name of the theme or module the file belongs to.
    /// </summary>
    public string ExtensionName { get; set; }

    /// <summary>
    /// Gets or sets the path of the file in its theme or module.
    /// </summary>
    public string RelativePath { get; set; }

    /// <summary>
    /// Gets or sets whether the file is written in Liquid, so its source can start a template. A Razor file can only be
    /// read.
    /// </summary>
    public bool IsLiquid { get; set; }

    /// <summary>
    /// Gets or sets whether the file belongs to the active theme or to a module that is on.
    /// </summary>
    public bool IsInUse { get; set; }

    /// <summary>
    /// Gets or sets the name of the theme or module whose file renders the shape instead of this one, or
    /// <see langword="null"/>.
    /// </summary>
    public string OverriddenBy { get; set; }

    /// <summary>
    /// Gets or sets whether the site has a template of its own by this name.
    /// </summary>
    public bool IsOnSite { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the profile's template by this name, or <see langword="null"/> when the profile has
    /// none.
    /// </summary>
    public string ProfileItemId { get; set; }

    /// <summary>
    /// Gets or sets whether the file changed since the profile's or the site's template was started from it, for example because the theme
    /// was updated.
    /// </summary>
    public bool HasChanged { get; set; }

    /// <summary>
    /// Gets or sets the source of the file. It is only read for one file, not for a list.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets what a template started from the file remembers about it, or <see langword="null"/> when the file
    /// isn't what renders the shape, or can't be copied. It is only read for one file, not for a list.
    /// </summary>
    public ThemeTemplateFile Origin { get; set; }
}
