using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Mcp.Services;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Controllers;

/// <summary>
/// The tools page of a remote MCP connection: what the server lists now against what an administrator accepted. A
/// tool is offered to the AI only while it is listed exactly as it was accepted, so a new or changed tool waits here
/// until it is reviewed.
/// </summary>
public sealed class McpConnectionToolsController : Controller
{
    private readonly ISourceCatalogManager<McpConnection> _manager;
    private readonly IMcpServerMetadataCacheProvider _metadataProvider;
    private readonly IMcpToolPinService _pinService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionToolsController"/> class.
    /// </summary>
    /// <param name="manager">The connection manager.</param>
    /// <param name="metadataProvider">The provider of what the servers list.</param>
    /// <param name="pinService">The service that keeps the accepted tools.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="localClock">The local clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpConnectionToolsController(
        ISourceCatalogManager<McpConnection> manager,
        IMcpServerMetadataCacheProvider metadataProvider,
        IMcpToolPinService pinService,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<McpConnectionToolsController> htmlLocalizer,
        IStringLocalizer<McpConnectionToolsController> stringLocalizer)
    {
        _manager = manager;
        _metadataProvider = metadataProvider;
        _pinService = pinService;
        _authorizationService = authorizationService;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the tools of a connection, fetched again from its server.
    /// </summary>
    /// <param name="id">The identifier of the connection.</param>
    [Admin("ai/mcp/connection/tools/{id}", "AIMcpConnectionTools")]
    public async Task<IActionResult> Index(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, McpPermissions.ManageMcpConnections))
        {
            return Forbid();
        }

        var connection = await _manager.FindByIdAsync(id);

        if (connection is null)
        {
            return NotFound();
        }

        // The administrator reviews what the server lists now, not what was cached before.
        await _metadataProvider.InvalidateAsync(connection.ItemId);
        var capabilities = await _metadataProvider.GetCapabilitiesAsync(connection);

        var changes = _pinService.GetChanges(connection, capabilities)
            .OrderBy(change => change.State == McpToolPinState.Accepted)
            .ThenBy(change => change.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var model = new McpConnectionToolsViewModel
        {
            ConnectionId = connection.ItemId,
            ConnectionName = connection.DisplayText,
            IsHealthy = capabilities?.IsHealthy ?? false,
            PendingCount = changes.Count(change => change.State != McpToolPinState.Accepted),
            UnsavedCount = changes.Count(change => change.State == McpToolPinState.Unsaved),
            TooManyTools = (capabilities?.Tools?.Count ?? 0) > DefaultMcpToolPinService.MaxToolsPerListing,
            List = new AdminListContext<McpToolPinChange>
            {
                Source = changes,
            },
        };

        if (connection.TryGet<McpConnectionToolPins>(out var pins) && pins.AcceptedUtc is { } acceptedUtc)
        {
            model.AcceptedLocal = await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(acceptedUtc, DateTimeKind.Utc)));
        }

        model.Options.BulkActions =
        [
            new SelectListItem(S["Accept"], nameof(McpConnectionToolsAction.Accept)),
            new SelectListItem(S["Revoke"], nameof(McpConnectionToolsAction.Revoke)),
        ];

        return View(model);
    }

    /// <summary>
    /// Accepts the selected tools as they were shown, or revokes them.
    /// </summary>
    /// <param name="id">The identifier of the connection.</param>
    /// <param name="options">The bulk action.</param>
    /// <param name="itemIds">The selected tools, each its reviewed hash and its name.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("ai/mcp/connection/tools/{id}", "AIMcpConnectionTools")]
    public async Task<IActionResult> IndexPost(string id, McpConnectionToolsOptions options, IEnumerable<string> itemIds)
    {
        if (!await _authorizationService.AuthorizeAsync(User, McpPermissions.ManageMcpConnections))
        {
            return Forbid();
        }

        var connection = await _manager.FindByIdAsync(id);

        if (connection is null)
        {
            return NotFound();
        }

        // Only tools this connection lists now (or has pinned) can be accepted, and only pinned ones revoked: a posted
        // name the page could not have shown is ignored. The pins are the ones the pin service decides with: the stored
        // ones, or, for a connection without stored pins, its first listing kept in memory, which the page shows as not
        // stored. Revoking compares with no listing, so every pinned tool is one the page could show. Accepting or
        // revoking stores only the stored pins with this change: the tools of a first listing kept in memory that are
        // not selected are not stored, and are no longer offered until they are accepted.
        var changes = _pinService.GetChanges(
            connection,
            options?.BulkAction == McpConnectionToolsAction.Accept ? await _metadataProvider.GetCapabilitiesAsync(connection) : null) ?? [];

        var pinned = new HashSet<string>(
            changes.Where(change => change.State != McpToolPinState.New).Select(change => change.Name),
            StringComparer.Ordinal);

        var listed = options?.BulkAction == McpConnectionToolsAction.Accept
            ? new HashSet<string>(changes.Select(change => change.Name), StringComparer.Ordinal)
            : pinned;

        var selected = McpToolReviewSelection.Parse(itemIds)
            .Where(change => listed.Contains(change.Name) && (change.State != McpToolPinState.Removed || pinned.Contains(change.Name)))
            .ToList();

        if (selected.Count == 0)
        {
            await _notifier.WarningAsync(H["Select the tools first."]);

            return RedirectToAction(nameof(Index), new { id });
        }

        switch (options?.BulkAction)
        {
            case McpConnectionToolsAction.Accept:
                // The hashes the administrator was shown: a tool the server changed since stays hidden.
                await _pinService.AcceptChangesAsync(connection, selected, HttpContext.RequestAborted);
                await _notifier.SuccessAsync(H.Plural(selected.Count, "1 tool was accepted.", "{0} tools were accepted."));
                break;

            case McpConnectionToolsAction.Revoke:
                await _pinService.RevokeToolsAsync(connection, selected.Select(change => change.Name), HttpContext.RequestAborted);
                await _notifier.SuccessAsync(H.Plural(selected.Count, "1 tool was revoked. It is not offered until it is accepted again.", "{0} tools were revoked. They are not offered until they are accepted again."));
                break;

            default:
                return BadRequest();
        }

        return RedirectToAction(nameof(Index), new { id });
    }
}
