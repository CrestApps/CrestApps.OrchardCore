using System.Globalization;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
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
/// Commerce &gt; Taxation &gt; Payroll tax updates: the rules that ship for each jurisdiction and year, which of them the
/// site doesn't have, and which it has with other figures. Someone adds them; nothing is added or replaced on its own.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class IncomeTaxUpdatesController : Controller
{
    private const string All = "all";

    private readonly ShippedIncomeTaxRuleCatalog _catalog;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAddressFormatProvider> _formats;
    private readonly IShapeFactory _shapeFactory;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public IncomeTaxUpdatesController(
        ShippedIncomeTaxRuleCatalog catalog,
        IAuthorizationService authorizationService,
        IEnumerable<IAddressFormatProvider> formats,
        IShapeFactory shapeFactory,
        ILocalClock localClock,
        INotifier notifier,
        IStringLocalizer<IncomeTaxUpdatesController> stringLocalizer,
        IHtmlLocalizer<IncomeTaxUpdatesController> htmlLocalizer)
    {
        _catalog = catalog;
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
                Source = [.. all ? await _catalog.ListEveryAsync(year, cancellationToken) : await _catalog.ListUsedAsync(year, cancellationToken)],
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

        var errors = await _catalog.AddAsync(set, replace ?? []);

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(await ReviewModelAsync(set));
        }

        await _notifier.SuccessAsync(H["The rules of {0} for {1} are on this site. Compare them with the agency's publication and mark them verified.", await TaxPlaceNames.FindAsync(_formats, set.Jurisdiction) ?? set.Jurisdiction, set.Year.ToString(CultureInfo.InvariantCulture)]);

        return RedirectToAction(nameof(Index));
    }

    private async Task<IncomeTaxUpdatesReviewViewModel> ReviewModelAsync(ShippedIncomeTaxRules set)
        => new() { Set = set, Name = await TaxPlaceNames.FindAsync(_formats, set.Jurisdiction) ?? set.Jurisdiction };
}
