namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// A finished look for a site: templates and stylesheets that become the items of an appearance profile. It names no
/// content type, so it works with the types a site has.
/// </summary>
/// <remarks>
/// The files hold <c>[[name]]</c> where the value of a parameter goes, and <c>[[#name]]...[[/name]]</c> around what is
/// left out when the parameter is empty, or <c>[[^name]]...[[/name]]</c> around what is left out when it isn't.
/// <c>[[#sections]]...[[/sections]]</c> is repeated for each section of the home page.
/// </remarks>
public sealed class ThemeStarterDesign
{
    /// <summary>
    /// Gets or sets the name that identifies the design, such as <c>hearth</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the design is called.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets what the design looks like.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the kind of site it suits.
    /// </summary>
    public string BestFor { get; set; }

    /// <summary>
    /// Gets or sets the address of a picture of the design, such as <c>~/My.Module/starter-designs/hearth.webp</c>.
    /// </summary>
    public string PreviewImage { get; set; }

    /// <summary>
    /// Gets or sets the place of the design in lists.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets how many sections the home page can have.
    /// </summary>
    public int MaxSections { get; set; } = 4;

    /// <summary>
    /// Gets or sets what can be changed about it.
    /// </summary>
    public List<ThemeStarterDesignParameter> Parameters { get; set; } = [];

    /// <summary>
    /// Gets or sets the Liquid of its front-end templates, by the name of the shape each one renders.
    /// </summary>
    public Dictionary<string, string> Templates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets its stylesheets, by name. They are on every page of the site and never in the admin.
    /// </summary>
    public Dictionary<string, string> Stylesheets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
