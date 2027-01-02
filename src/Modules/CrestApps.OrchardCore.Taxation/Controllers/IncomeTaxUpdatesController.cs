using System.Globalization;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.Controllers;

/// <summary>
/// Commerce &gt; Taxation &gt; Payroll tax updates: the rules that ship for each jurisdiction and year and the lists of records
/// modules ship, which of them the site doesn't have, and which it has with other figures. Someone adds them; nothing is added or replaced on its own.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class IncomeTaxUpdatesController : Controller
{
    private const string All = "all";

    private readonly ShippedIncomeTaxRuleCatalog _catalog;
    private readonly IEnumerable<IShippedTaxRecordSource> _records;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAddressFormatProvider> _formats;
    private readonly IShapeFactory _shapeFactory;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public IncomeTaxUpdatesController(
        ShippedIncomeTaxRuleCatalog catalog,
        IEnumerable<IShippedTaxRecordSource> records,
        IAuthorizationService authorizationService,
        IEnumerable<IAddressFormatProvider> formats,
        IShapeFactory shapeFactory,
        ILocalClock localClock,
        INotifier notifier,
        IStringLocalizer<IncomeTaxUpdatesController> stringLocalizer,
        IHtmlLocalizer<IncomeTaxUpdatesController> htmlLocalizer)
    {
        _catalog = catalog;
        _records = records;
        _authorizationService = authorizationService;
        _formats = formats;
        _shapeFactory = shapeFactory;
        _localClock = localClock;
        _notifier = notifier;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    [Admin("taxation/payroll-tax-updates", "IncomeTaxUpdatesIndex")]
    public async Task<IActionResult> Index(string show)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TaxationPermissions.ManageIncomeTaxRules))
        {
            return Forbid();
        }

        var cancellationToken = HttpContext.RequestAborted;
        var year = (await _localClock.GetLocalNowAsync()).Year;
        var all = string.Equals(show, All, StringComparison.OrdinalIgnoreCase);

        return View(new IncomeTaxUpdatesIndexViewModel
        {
            List = new AdminListContext<ShippedIncomeTaxRules>
            {
                Source = [.. await CompareRecordsAsync(cancellationToken), .. all ? await _catalog.ListEveryAsync(year, cancellationToken) : await _catalog.ListUsedAsync(year, cancellationToken)],
                ToolbarActions = await _shapeFactory.CreateAsync<IncomeTaxUpdatesFilterViewModel>("IncomeTaxUpdatesFilter", model => model.Shows =
                [
                    new SelectListItem(S["Used on this site"], string.Empty, !all),
                    new SelectListItem(S["Every jurisdiction"], All, all),
                ]),
            },
        });
    }

    [Admin("taxation/payroll-tax-updates/{id}", "IncomeTaxUpdatesReview")]
    public async Task<IActionResult> Review(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TaxationPermissions.ManageIncomeTaxRules))
        {
            return Forbid();
        }

        if (FindRecords(id) is { } records)
        {
            return await _authorizationService.AuthorizeAsync(User, records.Permission)
                ? View(await ReviewModelAsync(await records.CompareAsync(HttpContext.RequestAborted)))
                : Forbid();
        }

        return await _catalog.FindAsync(id, HttpContext.RequestAborted) is { } set
            ? View(await ReviewModelAsync(set))
            : NotFound();
    }

    [HttpPost]
    [ActionName(nameof(Review))]
    public async Task<IActionResult> ReviewPost(string id, string[] replace)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TaxationPermissions.ManageIncomeTaxRules))
        {
            return Forbid();
        }

        if (FindRecords(id) is { } records)
        {
            return await _authorizationService.AuthorizeAsync(User, records.Permission) ? await AddRecordsAsync(records, replace ?? []) : Forbid();
        }

        if (await _catalog.FindAsync(id, HttpContext.RequestAborted) is not { } set)
        {
            return NotFound();
        }

        // A tax table may be used by other taxes too, so it takes the permission its own page does.
        if (ShippedIncomeTaxRuleCatalog.ChangesTables(set, replace ?? []) && !await _authorizationService.AuthorizeAsync(User, TaxationPermissions.ManageTaxation))
        {
            ModelState.AddModelError(string.Empty, S["This update adds or replaces tax tables, so it needs the permission to manage taxation too."]);

            return View(await ReviewModelAsync(set));
        }

        if (HasErrors(await _catalog.AddAsync(set, replace ?? [])))
        {
            return View(await ReviewModelAsync(set));
        }

        await _notifier.SuccessAsync(H["The rules of {0} for {1} are on this site. Compare them with the agency's publication and mark them verified.", await TaxPlaceNames.FindAsync(_formats, set.Jurisdiction) ?? set.Jurisdiction, set.Year.ToString(CultureInfo.InvariantCulture)]);

        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> AddRecordsAsync(IShippedTaxRecordSource records, string[] replace)
    {
        var errors = await records.AddAsync(await records.CompareAsync(HttpContext.RequestAborted), replace, HttpContext.RequestAborted);

        if (HasErrors(errors))
        {
            // What wasn't refused is on the site now.
            return View(nameof(Review), await ReviewModelAsync(await records.CompareAsync(HttpContext.RequestAborted)));
        }

        await _notifier.SuccessAsync(H["The update of '{0}' is on this site.", records.Name.Value]);

        return RedirectToAction(nameof(Index));
    }

    private bool HasErrors(IReadOnlyList<string> errors)
    {
        foreach (var error in errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        return errors.Count > 0;
    }

    private IShippedTaxRecordSource FindRecords(string id)
        => _records.FirstOrDefault(records => string.Equals(records.Id, id, StringComparison.Ordinal));

    // The lists the person may change on their own pages.
    private async Task<IReadOnlyList<ShippedIncomeTaxRules>> CompareRecordsAsync(CancellationToken cancellationToken)
    {
        var sets = new List<ShippedIncomeTaxRules>();

        foreach (var records in _records)
        {
            if (await _authorizationService.AuthorizeAsync(User, records.Permission))
            {
                sets.Add(await records.CompareAsync(cancellationToken));
            }
        }

        return [.. sets.OrderBy(set => set.Name, StringComparer.CurrentCulture)];
    }

    private async Task<IncomeTaxUpdatesReviewViewModel> ReviewModelAsync(ShippedIncomeTaxRules set)
        => new() { Set = set, Name = set.Name ?? await TaxPlaceNames.FindAsync(_formats, set.Jurisdiction) ?? set.Jurisdiction };
}
