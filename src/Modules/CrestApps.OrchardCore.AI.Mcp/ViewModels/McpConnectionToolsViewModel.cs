using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.AI.Mcp.ViewModels;

/// <summary>
/// The tools page of a remote MCP connection: the tools the server lists now, each new, changed, accepted or removed
/// against the tools an administrator accepted.
/// </summary>
public class McpConnectionToolsViewModel
{
    /// <summary>
    /// Gets or sets the identifier of the connection.
    /// </summary>
    [BindNever]
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the name of the connection.
    /// </summary>
    [BindNever]
    public string ConnectionName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server answered when its tools were listed.
    /// </summary>
    [BindNever]
    public bool IsHealthy { get; set; }

    /// <summary>
    /// Gets or sets when tools were last accepted or revoked, in the user's time zone, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public DateTimeOffset? AcceptedLocal { get; set; }

    /// <summary>
    /// Gets or sets the number of tools that wait for a review (new, changed or removed).
    /// </summary>
    [BindNever]
    public int PendingCount { get; set; }

    /// <summary>
    /// Gets or sets how many tools are offered only from the first listing kept in memory, not from accepted tools stored
    /// on the connection.
    /// </summary>
    [BindNever]
    public int UnsavedCount { get; set; }

    /// <summary>
    /// Gets or sets whether the server lists more tools than a connection may offer, so it offers none.
    /// </summary>
    [BindNever]
    public bool TooManyTools { get; set; }

    /// <summary>
    /// Gets or sets the bulk action and the actions offered.
    /// </summary>
    public McpConnectionToolsOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the rows of the list.
    /// </summary>
    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The bulk action of the tools page of a remote MCP connection.
/// </summary>
public class McpConnectionToolsOptions
{
    /// <summary>
    /// Gets or sets the bulk action chosen.
    /// </summary>
    public McpConnectionToolsAction BulkAction { get; set; }

    /// <summary>
    /// Gets or sets the bulk actions offered.
    /// </summary>
    [BindNever]
    public List<SelectListItem> BulkActions { get; set; } = [];
}

/// <summary>
/// What the tools page of a remote MCP connection does with the selected tools.
/// </summary>
public enum McpConnectionToolsAction
{
    /// <summary>
    /// Nothing.
    /// </summary>
    None,

    /// <summary>
    /// Accept the selected tools as they were shown, or forget a removed tool.
    /// </summary>
    Accept,

    /// <summary>
    /// Stop offering the selected tools until they are accepted again.
    /// </summary>
    Revoke,
}
