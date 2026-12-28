using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.AI.Mcp.ViewModels;

/// <summary>
/// Backs the per-tool overrides of an MCP connection's access rule: one row per remote tool the connection's
/// administrators accepted, or that has an override.
/// </summary>
public class McpConnectionToolAccessViewModel
{
    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    public List<McpToolAccessRowViewModel> Tools { get; set; } = [];

    /// <summary>
    /// Gets or sets the identifier of the connection, empty while it is created.
    /// </summary>
    [BindNever]
    public string ConnectionId { get; set; }
}

/// <summary>
/// The override of one remote tool. <see cref="AIToolCallers.Default"/> and <see cref="AIToolKind.Unspecified"/> keep the
/// connection's choice.
/// </summary>
public class McpToolAccessRowViewModel
{
    /// <summary>
    /// Gets or sets the remote tool's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets who may call the tool, or <see cref="AIToolCallers.Default"/> for the connection's choice.
    /// </summary>
    public AIToolCallers Callers { get; set; }

    /// <summary>
    /// Gets or sets the permissions, any of which lets a caller in, when <see cref="Callers"/> is
    /// <see cref="AIToolCallers.Permissions"/>.
    /// </summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>
    /// Gets or sets what the tool does, or <see cref="AIToolKind.Unspecified"/> for the connection's choice.
    /// </summary>
    public AIToolKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether a person approves each call of this tool, on top of the connection's choice.
    /// </summary>
    public bool RequiresApproval { get; set; }

    /// <summary>
    /// Gets or sets the permissions to pick from, with the row's saved ones that are not known any more. Not posted back.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> PermissionOptions { get; set; } = [];
}
