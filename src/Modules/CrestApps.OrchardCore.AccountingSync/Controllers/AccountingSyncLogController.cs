using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync.Controllers;

[Admin]
public sealed class AccountingSyncLogController : Controller
{
    private readonly AccountingSyncEntryStore _store;
    private readonly IAccountingSyncService _syncService;
    private readonly LeasedWorkRunner<AccountingSyncEntry> _runner;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly ISiteService _siteService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public AccountingSyncLogController(
        AccountingSyncEntryStore store,
        IAccountingSyncService syncService,
        LeasedWorkRunner<AccountingSyncEntry> runner,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        ISiteService siteService,
        INotifier notifier,
        IHtmlLocalizer<AccountingSyncLogController> htmlLocalizer,
        IStringLocalizer<AccountingSyncLogController> stringLocalizer)
    {
        _store = store;
        _syncService = syncService;
        _runner = runner;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _siteService = siteService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("accounting-sync/log", "AccountingSyncLogIndex")]
    public async Task<IActionResult> Index(string q, string kind, string status, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AccountingSyncPermissions.ViewAccountingSyncLog))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = new AccountingSyncLogQuery
        {
            Search = q,
            Kind = string.IsNullOrEmpty(kind) ? null : kind,
            Status = Enum.TryParse<LeasedWorkItemStatus>(status, out var parsed) ? parsed : null,
        };

        var (count, entries) = await _store.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (!string.IsNullOrEmpty(kind))
        {
            routeData.Values.TryAdd("kind", kind);
        }

        if (!string.IsNullOrEmpty(status))
        {
            routeData.Values.TryAdd("status", status);
        }

        var model = new AccountingSyncLogIndexViewModel
        {
            Search = q,
            Kind = kind,
            Status = status,
            CanManage = await _authorizationService.AuthorizeAsync(User, AccountingSyncPermissions.ManageAccountingSync),
            HasProvider = (await _siteService.GetSettingsAsync<AccountingSyncSettings>()).HasProvider(),
            List = new AdminListContext<AccountingSyncEntry>
            {
                Source = entries,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        };

        var kinds = new List<SelectListItem>
        {
            new(S["Every kind"], string.Empty, string.IsNullOrEmpty(kind)),
            new(S["Invoices"], AccountingSyncConstants.EntryKinds.Invoice, kind == AccountingSyncConstants.EntryKinds.Invoice),
            new(S["Credit notes"], AccountingSyncConstants.EntryKinds.CreditNote, kind == AccountingSyncConstants.EntryKinds.CreditNote),
            new(S["Invoice voids"], AccountingSyncConstants.EntryKinds.InvoiceVoid, kind == AccountingSyncConstants.EntryKinds.InvoiceVoid),
            new(S["Payment checks"], AccountingSyncConstants.EntryKinds.Payment, kind == AccountingSyncConstants.EntryKinds.Payment),
            new(S["Prepaid releases"], AccountingSyncConstants.EntryKinds.DeferredRevenueRelease, kind == AccountingSyncConstants.EntryKinds.DeferredRevenueRelease),
        };

        var statuses = new List<SelectListItem>
        {
            new(S["Every state"], string.Empty, query.Status is null),
            new(S["Queued or waiting"], nameof(LeasedWorkItemStatus.Pending), query.Status == LeasedWorkItemStatus.Pending),
            new(S["Sending"], nameof(LeasedWorkItemStatus.Claimed), query.Status == LeasedWorkItemStatus.Claimed),
            new(S["Done"], nameof(LeasedWorkItemStatus.Completed), query.Status == LeasedWorkItemStatus.Completed),
            new(S["Failed"], nameof(LeasedWorkItemStatus.DeadLettered), query.Status == LeasedWorkItemStatus.DeadLettered),
        };

        model.List.ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync(
            "AccountingSyncLog",
            "accounting-sync-log-filter",
            new AdminListFilter("kind", kinds, S["Filter by kind"], S["Kind"]),
            new AdminListFilter("status", statuses, S["Filter by state"], S["State"]));

        return View(model);
    }

    [HttpPost]
    [Admin("accounting-sync/log/retry/{id}", "AccountingSyncLogRetry")]
    public async Task<IActionResult> Retry(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AccountingSyncPermissions.ManageAccountingSync))
        {
            return Forbid();
        }

        if (await _syncService.RetryAsync(id, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The entry is sent again now."]);
        }
        else
        {
            await _notifier.WarningAsync(H["The entry is being sent or is done, so it was left as it is."]);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("accounting-sync/log/run", "AccountingSyncLogRun")]
    public async Task<IActionResult> Run()
    {
        if (!await _authorizationService.AuthorizeAsync(User, AccountingSyncPermissions.ManageAccountingSync))
        {
            return Forbid();
        }

        // Nothing can be sent before an accounting package is chosen.
        if (!(await _siteService.GetSettingsAsync<AccountingSyncSettings>()).HasProvider())
        {
            await _notifier.WarningAsync(H["Choose an accounting package under 'Settings' > 'Integrations' > 'Accounting' first."]);

            return RedirectToAction(nameof(Index));
        }

        var queued = await _syncService.QueueMissedDocumentsAsync(HttpContext.RequestAborted);
        var (sent, _) = await _runner.RunDueAsync(HttpContext.RequestAborted);

        await _notifier.SuccessAsync(H["{0} document(s) queued and {1} entry(ies) sent. Entries that failed stay in the log with the reason.", queued, sent]);

        if (queued >= AccountingSyncConstants.MaxMissedDocumentsPerRun)
        {
            await _notifier.InformationAsync(H["More documents are waiting to be queued. The next ones follow every few minutes, or click 'Sync now' again."]);
        }

        return RedirectToAction(nameof(Index));
    }
}
