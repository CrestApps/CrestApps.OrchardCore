using System.Globalization;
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
    private readonly IEnumerable<IIncomeTaxJurisdictionProvider> _jurisdictions;
    private readonly IIncomeTaxRuleManager _rules;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public IncomeTaxUpdatesController(
        ShippedIncomeTaxRuleCatalog catalog,
        IEnumerable<IIncomeTaxJurisdictionProvider> jurisdictions,
        IIncomeTaxRuleManager rules,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        ILocalClock localClock,
        INotifier notifier,
        IStringLocalizer<IncomeTaxUpdatesController> stringLocalizer,
        IHtmlLocalizer<IncomeTaxUpdatesController> htmlLocalizer)
    {
        _catalog = catalog;
        _jurisdictions = jurisdictions;
        _rules = rules;
        _authorizationService = authorizationService;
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
        var sets = await _catalog.ListAsync((await _localClock.GetLocalNowAsync()).Year, cancellationToken);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var provider in _jurisdictions)
        {
            used.UnionWith(await provider.ListAsync(cancellationToken));
        }

        // A site that pays nobody yet still has the places it has rules for.
        used.UnionWith((await _rules.ListAsync(cancellationToken)).Select(rule => string.Join('-', (rule.CollectedBy ?? rule.Jurisdiction ?? string.Empty).Split('-').Take(2))));

        var all = string.Equals(show, All, StringComparison.OrdinalIgnoreCase);

        return View(new IncomeTaxUpdatesIndexViewModel
        {
            List = new AdminListContext<ShippedIncomeTaxRules>
            {
                Source = [.. sets.Where(set => all || IsUsed(set, used))],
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
            ? View(new IncomeTaxUpdatesReviewViewModel { Set = set })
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

        var errors = await _catalog.AddAsync(set, replace ?? []);

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(new IncomeTaxUpdatesReviewViewModel { Set = set });
        }

        await _notifier.SuccessAsync(H["The rules of {0} for {1} are on this site. Compare them with the agency's publication and mark them verified.", set.Jurisdiction, set.Year.ToString(CultureInfo.InvariantCulture)]);

        return RedirectToAction(nameof(Index));
    }

    private static bool IsUsed(ShippedIncomeTaxRules set, HashSet<string> used)
        => used.Contains(set.Jurisdiction)
            || (!set.Jurisdiction.Contains('-', StringComparison.Ordinal) && used.Any(code => code.StartsWith(set.Jurisdiction + "-", StringComparison.OrdinalIgnoreCase)));
}
