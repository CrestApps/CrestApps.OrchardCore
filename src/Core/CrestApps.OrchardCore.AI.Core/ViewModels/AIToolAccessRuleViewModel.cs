using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AI.Core.ViewModels;

/// <summary>
/// Backs the "Who may use it" editor of a tool configured as data: a tool instance, a remote MCP or A2A connection, an
/// agent profile, or a prompt or resource of the site's MCP server. One shape (<c>AIToolAccessRule_Edit</c>) renders it
/// for all of them; the flags say which rows the record has.
/// </summary>
public class AIToolAccessRuleViewModel
{
    /// <summary>
    /// Gets or sets who may call the tool.
    /// </summary>
    public AIToolCallers Callers { get; set; }

    /// <summary>
    /// Gets or sets the permissions, any of which lets a caller in, when <see cref="Callers"/> is
    /// <see cref="AIToolCallers.Permissions"/>.
    /// </summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>
    /// Gets or sets what the tool does.
    /// </summary>
    public AIToolKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether a person approves each call, on top of what the kind needs.
    /// </summary>
    public bool RequiresApproval { get; set; }

    /// <summary>
    /// Gets or sets whether the site's MCP server may offer the tool.
    /// </summary>
    public bool ExposeToMcp { get; set; }

    /// <summary>
    /// Gets or sets whether WebMCP may offer the tool to the browser.
    /// </summary>
    public bool ExposeToWebMcp { get; set; }

    /// <summary>
    /// Gets or sets whether the editor shows the kind. Not posted back.
    /// </summary>
    [BindNever]
    public bool ShowKind { get; set; }

    /// <summary>
    /// Gets or sets whether the editor shows "Requires approval". Not posted back.
    /// </summary>
    [BindNever]
    public bool ShowApproval { get; set; }

    /// <summary>
    /// Gets or sets whether the editor shows "Expose to MCP" and "Expose to WebMCP". Not posted back.
    /// </summary>
    [BindNever]
    public bool ShowExposure { get; set; }

    /// <summary>
    /// Gets or sets whether "Anyone" may be chosen. Not posted back.
    /// </summary>
    [BindNever]
    public bool AllowsAnyone { get; set; } = true;

    /// <summary>
    /// Gets or sets the lowest kind the record may have, from its source. Not posted back.
    /// </summary>
    [BindNever]
    public AIToolKind MinimumKind { get; set; }

    /// <summary>
    /// Gets or sets the kind the record has when <see cref="Kind"/> is not set. Not posted back.
    /// </summary>
    [BindNever]
    public AIToolKind DefaultKind { get; set; }

    /// <summary>
    /// Gets or sets the name of the record's own permission, the default. Not posted back.
    /// </summary>
    [BindNever]
    public string DefaultPermissionName { get; set; }

    /// <summary>
    /// Gets or sets the description of the record's own permission. Not posted back.
    /// </summary>
    [BindNever]
    public string DefaultPermissionDescription { get; set; }

    /// <summary>
    /// Gets or sets the permissions to pick from. Not posted back.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> PermissionOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds to pick from, from the lowest the record may have. Not posted back.
    /// </summary>
    [BindNever]
    public IList<AIToolKind> KindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the hint under the editor, which says what the rule covers. Not posted back.
    /// </summary>
    [BindNever]
    public string Hint { get; set; }
}
