using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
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

/// <summary>
/// Settings &gt; Integrations &gt; RMM Account Mappings.
/// </summary>
[Admin]
public sealed class RmmAccountMappingsController : CatalogAdminController<RmmAccountMapping>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAccountMappingsController"/> class.
    /// </summary>
    public RmmAccountMappingsController(
        ICatalogManager<RmmAccountMapping> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RmmAccountMapping> displayManager,
        INotifier notifier,
        IHtmlLocalizer<RmmAccountMappingsController> htmlLocalizer,
        IStringLocalizer<RmmAccountMappingsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => RmmPermissions.ManageIntegrations;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["RMM account mapping"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New RMM account mapping"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The organization is mapped. Its devices and alerts go to the account from the next sync or alert."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The account mapping has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The account mapping has been removed. The organization's alerts go to the triage desk again."];

    /// <inheritdoc/>
    protected override string GetName(RmmAccountMapping entry)
        => entry?.ExternalOrganizationName ?? entry?.ExternalOrganizationId;

    /// <inheritdoc/>
    protected override IEnumerable<RmmAccountMapping> OrderAll(IEnumerable<RmmAccountMapping> entries)
        => entries.OrderBy(entry => entry.ExternalOrganizationName ?? entry.ExternalOrganizationId, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Lists the mappings.</summary>
    [Admin("integrations/rmm/mappings", "RmmAccountMappingsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>Shows the editor of a new mapping.</summary>
    [Admin("integrations/rmm/mappings/create", "RmmAccountMappingsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>Saves a new mapping.</summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("integrations/rmm/mappings/create", "RmmAccountMappingsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>Shows the editor of a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [Admin("integrations/rmm/mappings/edit/{id}", "RmmAccountMappingsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>Saves a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("integrations/rmm/mappings/edit/{id}", "RmmAccountMappingsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>Deletes a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [HttpPost]
    [Admin("integrations/rmm/mappings/delete/{id}", "RmmAccountMappingsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}

/// <summary>
/// Settings &gt; Integrations &gt; RMM Alerts: what the tools raised, and the tickets they opened.
/// </summary>
[Admin]
public sealed class RmmAlertsController : Controller
{
    private readonly RmmAlertStore _alerts;
    private readonly RmmConnectionStore _connections;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAlertsController"/> class.
    /// </summary>
    public RmmAlertsController(RmmAlertStore alerts, RmmConnectionStore connections, IAuthorizationService authorizationService, IStringLocalizer<RmmAlertsController> stringLocalizer)
    {
        _alerts = alerts;
        _connections = connections;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>Lists the alerts, the latest first.</summary>
    [Admin("integrations/rmm/alerts", "RmmAlertsIndex")]
    public async Task<IActionResult> Index(RmmAlertListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, RmmPermissions.ManageIntegrations))
        {
            return Forbid();
        }

        options ??= new RmmAlertListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (alerts, count) = await _alerts.PageAsync(options.ConnectionId, options.Status, pager.GetStartIndex(), pager.PageSize, options.Search, HttpContext.RequestAborted);
        var connections = await _connections.GetAllAsync(HttpContext.RequestAborted);

        options.Connections =
        [
            new SelectListItem(S["Any connection"], string.Empty, string.IsNullOrEmpty(options.ConnectionId)),
            .. connections.OrderBy(connection => connection.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(connection => new SelectListItem(connection.Name, connection.ItemId, connection.ItemId == options.ConnectionId)),
        ];
        options.Statuses =
        [
            new SelectListItem(S["Open or cleared"], string.Empty, options.Status is null),
            new SelectListItem(S["Open"], nameof(RmmAlertStatus.Open), options.Status == RmmAlertStatus.Open),
            new SelectListItem(S["Cleared"], nameof(RmmAlertStatus.Cleared), options.Status == RmmAlertStatus.Cleared),
        ];

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            routeData.Values["Options.Search"] = options.Search;
        }

        if (!string.IsNullOrEmpty(options.ConnectionId))
        {
            routeData.Values["Options.ConnectionId"] = options.ConnectionId;
        }

        if (options.Status is { } status)
        {
            routeData.Values["Options.Status"] = status.ToString();
        }

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "RmmAlerts",
            "rmm-alerts-form",
            new AdminListFilter("Options.ConnectionId", options.Connections, S["Filter by connection"], S["Connection"]),
            new AdminListFilter("Options.Status", options.Statuses, S["Filter by state"], S["State"]));

        return View(new RmmAlertListViewModel
        {
            Options = options,
            List = new AdminListContext<RmmAlert>
            {
                Source = alerts,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("integrations/rmm/alerts", "RmmAlertsIndex")]
    public IActionResult IndexFilterPost(RmmAlertListOptions options)
        => RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            ["Options.Search"] = string.IsNullOrWhiteSpace(options?.Search) ? null : options.Search.Trim(),
            ["Options.ConnectionId"] = options?.ConnectionId,
            ["Options.Status"] = options?.Status?.ToString(),
        });
}
