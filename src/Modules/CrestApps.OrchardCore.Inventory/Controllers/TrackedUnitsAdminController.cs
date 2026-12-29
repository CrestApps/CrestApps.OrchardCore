using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Controllers;

/// <summary>
/// Commerce › Serial Numbers: the serial numbers and lots recorded as stock was received, where each is, and to whom
/// it was issued.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
public sealed class TrackedUnitsAdminController : Controller
{
    private const string AccountSearchRouteName = "CrestApps.Accounts.Search";

    private readonly TrackedUnitStore _store;
    private readonly TrackedUnitManager _manager;
    private readonly IStockIssueService _issues;
    private readonly IInventoryLocationService _locations;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly IDisplayManager<TrackedUnitEditViewModel> _editorDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IContentManager _contentManager;
    private readonly INotifier _notifier;
    private readonly ISession _session;
    private readonly PagerOptions _pagerOptions;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public TrackedUnitsAdminController(
        TrackedUnitStore store,
        TrackedUnitManager manager,
        IStockIssueService issues,
        IInventoryLocationService locations,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        IDisplayManager<TrackedUnitEditViewModel> editorDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IContentManager contentManager,
        INotifier notifier,
        ISession session,
        IOptions<PagerOptions> pagerOptions,
        IStringLocalizer<TrackedUnitsAdminController> stringLocalizer,
        IHtmlLocalizer<TrackedUnitsAdminController> htmlLocalizer)
    {
        _store = store;
        _manager = manager;
        _issues = issues;
        _locations = locations;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _editorDisplayManager = editorDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _contentManager = contentManager;
        _notifier = notifier;
        _session = session;
        _pagerOptions = pagerOptions.Value;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [Admin("serial-numbers", "TrackedUnitsIndex")]
    public async Task<IActionResult> Index(TrackedUnitIndexOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        options ??= new TrackedUnitIndexOptions();

        var pager = new Pager(pagerParameters, _pagerOptions);
        var query = new TrackedUnitQuery { Search = options.Search };

        if (Enum.TryParse<TrackedUnitStatus>(options.Show, ignoreCase: true, out var status))
        {
            query.Status = status;
        }

        var (count, units) = await _store.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        options.Filters =
        [
            new SelectListItem(S["All"], string.Empty, string.IsNullOrEmpty(options.Show)),
            new SelectListItem(S["In stock"], nameof(TrackedUnitStatus.InStock), options.Show == nameof(TrackedUnitStatus.InStock)),
            new SelectListItem(S["Issued"], nameof(TrackedUnitStatus.Issued), options.Show == nameof(TrackedUnitStatus.Issued)),
        ];

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            routeData.Values["Options.Search"] = options.Search;
        }

        if (!string.IsNullOrWhiteSpace(options.Show))
        {
            routeData.Values["Options.Show"] = options.Show;
        }

        return View(new TrackedUnitIndexViewModel
        {
            Options = options,
            List = new AdminListContext<TrackedUnit>
            {
                Source = units,
                Pager = await _shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync("TrackedUnits", "tracked-units-filter", new AdminListFilter("Options.Show", options.Filters, S["Show"], S["Show"])),
            },
        });
    }

    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("serial-numbers", "TrackedUnitsIndex")]
    public async Task<IActionResult> IndexFilterPost(TrackedUnitIndexOptions options)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        var values = new RouteValueDictionary();

        if (!string.IsNullOrWhiteSpace(options?.Search))
        {
            values["Options.Search"] = options.Search;
        }

        if (!string.IsNullOrWhiteSpace(options?.Show))
        {
            values["Options.Show"] = options.Show;
        }

        return RedirectToAction(nameof(Index), values);
    }

    [Admin("serial-numbers/{unitId}", "TrackedUnitsEdit")]
    public async Task<IActionResult> Edit(string unitId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ViewInventory))
        {
            return Forbid();
        }

        if (await FindAsync(unitId) is not { } unit)
        {
            return NotFound();
        }

        var model = new TrackedUnitEditViewModel();

        await PopulateAsync(model, unit);
        model.Editor = await _editorDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("serial-numbers/{unitId}", "TrackedUnitsEdit")]
    public async Task<IActionResult> EditPost(string unitId, TrackedUnitEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        if (await FindAsync(unitId) is not { } unit)
        {
            return NotFound();
        }

        unit.Note = string.IsNullOrWhiteSpace(model?.Note) ? null : model.Note.Trim();

        if (unit.Kind == StockTracking.Lot)
        {
            unit.ExpiresOn = model?.ExpiresOn is { } expires ? DateOnly.FromDateTime(expires) : null;
        }

        await _manager.UpdateAsync(unit, cancellationToken: HttpContext.RequestAborted);

        if (await CommitAsync())
        {
            await _notifier.SuccessAsync(H["{0} saved.", unit.Number]);
        }

        return RedirectToAction(nameof(Edit), new { unitId });
    }

    [HttpPost]
    [Admin("serial-numbers/{unitId}/issue", "TrackedUnitsIssue")]
    public async Task<IActionResult> Issue(string unitId, TrackedUnitEditViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory))
        {
            return Forbid();
        }

        if (await FindAsync(unitId) is not { } unit)
        {
            return NotFound();
        }

        var quantity = unit.Kind == StockTracking.Serial ? 1 : model?.IssueQuantity ?? 0;
        var result = await _issues.IssueAsync(new StockIssue
        {
            StockItemId = unit.StockItemId,
            LocationId = unit.LocationId,
            Quantity = quantity,
            SerialNumbers = unit.Kind == StockTracking.Serial ? [unit.Number] : [],
            LotNumber = unit.Kind == StockTracking.Lot ? unit.Number : null,
            AccountId = string.IsNullOrWhiteSpace(model?.IssueAccountId) ? null : model.IssueAccountId.Trim(),
            Reason = string.IsNullOrWhiteSpace(model?.IssueReason) ? S["Issued by {0}.", User.Identity?.Name ?? string.Empty].Value : model.IssueReason.Trim(),
        }, StockActor.ForUser(User), HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await _session.CancelAsync();

            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(new LocalizedHtmlString(error, "{0}", false, error));
            }
        }
        else if (await CommitAsync())
        {
            await _notifier.SuccessAsync(H["Issued {0} of {1}.", quantity, unit.Number]);
        }

        return RedirectToAction(nameof(Edit), new { unitId });
    }

    private async Task<bool> CommitAsync()
    {
        try
        {
            await _session.SaveChangesAsync(HttpContext.RequestAborted);

            return true;
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();
            await _notifier.ErrorAsync(H["The stock changed while you were working on it. Nothing was saved; try again."]);

            return false;
        }
    }

    private async Task<TrackedUnit> FindAsync(string unitId)
        => string.IsNullOrEmpty(unitId) ? null : await _manager.FindByIdAsync(unitId, HttpContext.RequestAborted);

    private async Task PopulateAsync(TrackedUnitEditViewModel model, TrackedUnit unit)
    {
        model.UnitId = unit.ItemId;
        model.Note = unit.Note;
        model.ExpiresOn = unit.ExpiresOn?.ToDateTime(TimeOnly.MinValue);
        model.Unit = unit;
        model.CanManage = await _authorizationService.AuthorizeAsync(User, InventoryPermissions.ManageInventory);
        var locations = await _locations.GetLocationsAsync();

        model.LocationName = locations.FirstOrDefault(location => location.LocationId == unit.LocationId)?.Name ?? unit.LocationId;
        model.LocationNames = locations.ToDictionary(location => location.LocationId, location => location.Name, StringComparer.Ordinal);
        model.AccountSearchEndpoint = Url.RouteUrl(AccountSearchRouteName);
        model.AssetUrl = string.IsNullOrEmpty(unit.AssetId) ? null : Url.Content($"~/Admin/assets/view/{unit.AssetId}");

        var accountIds = unit.Issues.Select(issue => issue.AccountId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (accountIds.Length > 0)
        {
            model.AccountNames = (await _contentManager.GetAsync(accountIds, VersionOptions.Latest)).ToDictionary(item => item.ContentItemId, item => item.DisplayText, StringComparer.Ordinal);
        }
    }
}
