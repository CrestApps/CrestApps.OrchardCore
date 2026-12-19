namespace CrestApps.OrchardCore.AI.WebMcp.Models;

/// <summary>
/// The site settings of the WebMCP feature. <see cref="Services.WebMcpOptionsConfiguration"/> loads them into
/// <see cref="CrestApps.Core.AI.WebMcp.Models.WebMcpOptions"/> and <see cref="WebMcpPageOptions"/>.
/// </summary>
public sealed class WebMcpSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether every selectable tool and tool instance is given to browser agents.
    /// When <see langword="false"/> (the default), only the tools in <see cref="Tools"/> are given.
    /// </summary>
    public bool ExposeAllTools { get; set; }

    /// <summary>
    /// Gets or sets the names of the tools and tool instances given to browser agents when
    /// <see cref="ExposeAllTools"/> is <see langword="false"/>.
    /// </summary>
    public IList<string> Tools { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether admin pages offer WebMCP tools. The default is <see langword="true"/>.
    /// </summary>
    public bool EnableOnAdminPages { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether front-end pages offer WebMCP tools. The default is <see langword="false"/>.
    /// </summary>
    public bool EnableOnFrontEndPages { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the pages that get the WebMCP scripts also get the page tools, which
    /// read the page, point at what it shows, list its links, open another page of the site, and read, fill and submit
    /// its forms. The default is <see langword="true"/>.
    /// </summary>
    public bool EnablePageTools { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether front-end pages offer storefront tools to visitors who are not signed
    /// in, and to signed-in users without the WebMCP permission: the selected tools that are marked safe for anonymous
    /// callers, such as searching products and using the visitor's own cart. The default is <see langword="false"/>.
    /// </summary>
    public bool EnableStorefrontTools { get; set; }
}
