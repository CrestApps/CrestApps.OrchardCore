using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Integrations.Rmm.Controllers;

/// <summary>
/// Settings &gt; Integrations &gt; RMM Connections.
/// </summary>
[Admin]
public sealed class RmmConnectionsController : CatalogAdminController<RmmConnection>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RmmConnectionsController"/> class.
    /// </summary>
    public RmmConnectionsController(
        ICatalogManager<RmmConnection> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RmmConnection> displayManager,
        INotifier notifier,
        IHtmlLocalizer<RmmConnectionsController> htmlLocalizer,
        IStringLocalizer<RmmConnectionsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => RmmPermissions.ManageIntegrations;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["RMM connection"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New RMM connection"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The RMM connection has been added. Copy its webhook address into the RMM tool."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The RMM connection has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The RMM connection has been removed."];

    /// <inheritdoc/>
    protected override string GetName(RmmConnection entry)
        => entry?.Name;

    /// <summary>Lists the connections.</summary>
    [Admin("integrations/rmm/connections", "RmmConnectionsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>Shows the editor of a new connection.</summary>
    [Admin("integrations/rmm/connections/create", "RmmConnectionsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>Saves a new connection.</summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("integrations/rmm/connections/create", "RmmConnectionsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>Shows the editor of a connection.</summary>
    /// <param name="id">The connection's id.</param>
    [Admin("integrations/rmm/connections/edit/{id}", "RmmConnectionsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>Saves a connection.</summary>
    /// <param name="id">The connection's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("integrations/rmm/connections/edit/{id}", "RmmConnectionsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>Deletes a connection.</summary>
    /// <param name="id">The connection's id.</param>
    [HttpPost]
    [Admin("integrations/rmm/connections/delete/{id}", "RmmConnectionsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);

    /// <summary>Syncs a connection's devices now.</summary>
    /// <param name="id">The connection's id.</param>
    /// <param name="sync">The sync service.</param>
    [HttpPost]
    [Admin("integrations/rmm/connections/sync/{id}", "RmmConnectionsSync")]
    public async Task<IActionResult> Sync(string id, [FromServices] IRmmSyncService sync)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (string.IsNullOrEmpty(id) || await Manager.FindByIdAsync(id) is not { } connection)
        {
            return NotFound();
        }

        var result = await sync.SyncAsync(connection, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await Notifier.SuccessAsync(H["{0} devices synced; {1} belong to organizations nobody mapped.", result.Devices.Count, result.Unmapped]);
        }
        else
        {
            await Notifier.ErrorAsync(H["The devices could not be synced. {0}", result.Error]);
        }

        return RedirectToAction(nameof(Index));
    }
}
