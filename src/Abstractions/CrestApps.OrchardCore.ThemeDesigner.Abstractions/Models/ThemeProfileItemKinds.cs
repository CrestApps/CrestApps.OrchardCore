using CrestApps.OrchardCore.SiteResources.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// The names of the kinds of items the Theme Designer brings itself. A module adds its own with
/// <c>ThemeProfileItemOptions</c>.
/// </summary>
public static class ThemeProfileItemKinds
{
    /// <summary>
    /// A front-end shape template.
    /// </summary>
    public const string SiteTemplate = "SiteTemplate";

    /// <summary>
    /// An admin shape template.
    /// </summary>
    public const string AdminTemplate = "AdminTemplate";

    /// <summary>
    /// A stylesheet.
    /// </summary>
    public const string Stylesheet = "Stylesheet";

    /// <summary>
    /// A script.
    /// </summary>
    public const string Script = "Script";

    /// <summary>
    /// A layer: a name for the conditions under which its widgets show. The 'Theme Designer Layers' feature brings it.
    /// </summary>
    public const string Layer = "Layer";

    /// <summary>
    /// A widget: content of a widget type, with the zone and the layer it is in. The 'Theme Designer Layers' feature
    /// brings it.
    /// </summary>
    public const string Widget = "Widget";

    /// <summary>
    /// Gets the kind of the templates of a side of the site.
    /// </summary>
    /// <param name="scope">The side of the site.</param>
    public static string GetTemplateKind(ThemeDesignScope scope)
        => scope == ThemeDesignScope.Admin ? AdminTemplate : SiteTemplate;

    /// <summary>
    /// Gets the kind of a stylesheet or script.
    /// </summary>
    /// <param name="type">Whether it is a stylesheet or a script.</param>
    public static string GetResourceKind(SiteResourceType type)
        => type == SiteResourceType.Script ? Script : Stylesheet;

    /// <summary>
    /// Gets whether a kind is a front-end or admin template.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public static bool IsTemplate(string kind)
        => kind is SiteTemplate or AdminTemplate;

    /// <summary>
    /// Gets whether a kind is a stylesheet or a script.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public static bool IsResource(string kind)
        => kind is Stylesheet or Script;

    /// <summary>
    /// Gets the side of the site a template kind belongs to.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public static ThemeDesignScope GetScope(string kind)
        => kind == AdminTemplate ? ThemeDesignScope.Admin : ThemeDesignScope.Site;
}
