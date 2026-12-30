using System.Globalization;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.Controllers;

/// <summary>
/// Commerce &gt; Taxation &gt; Payroll tax coverage: for each jurisdiction, the taxes on wages the country packs expect, which
/// of them the site has rules for in a year, and how far their figures were checked. It only reads.
/// </summary>
[Admin]
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class PayrollTaxCoverageController : Controller
{
    private const string MissingOnly = "missing";

    private readonly PayrollTaxCoverageReader _reader;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShapeFactory _shapeFactory;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public PayrollTaxCoverageController(
        PayrollTaxCoverageReader reader,
        IAuthorizationService authorizationService,
        IShapeFactory shapeFactory,
        ILocalClock localClock,
        IStringLocalizer<PayrollTaxCoverageController> stringLocalizer)
    {
        _reader = reader;
        _authorizationService = authorizationService;
        _shapeFactory = shapeFactory;
        _localClock = localClock;
        S = stringLocalizer;
    }

    [Admin("taxation/payroll-tax-coverage", "PayrollTaxCoverageIndex")]
    public async Task<IActionResult> Index(int? year, string show)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TaxationPermissions.ManageIncomeTaxRules))
        {
            return Forbid();
        }

        var today = (await _localClock.GetLocalNowAsync()).Year;
        var chosen = year is > 1900 and < 3000 ? year.Value : today;
        var missingOnly = string.Equals(show, MissingOnly, StringComparison.OrdinalIgnoreCase);
        var rows = await _reader.ReadAsync(chosen, HttpContext.RequestAborted);

        return View(new PayrollTaxCoverageIndexViewModel
        {
            Year = chosen,
            List = new AdminListContext<PayrollTaxCoverage>
            {
                Source = [.. rows.Where(row => !missingOnly || row.IsIncomplete)],
                ToolbarActions = await _shapeFactory.CreateAsync<PayrollTaxCoverageFilterViewModel>("PayrollTaxCoverageFilter", model =>
                {
                    model.Years = [.. Enumerable.Range(today - 1, 3).Select(candidate => new SelectListItem(candidate.ToString(CultureInfo.CurrentCulture), candidate.ToString(CultureInfo.InvariantCulture), candidate == chosen))];
                    model.Shows =
                    [
                        new SelectListItem(S["Every jurisdiction"], string.Empty, !missingOnly),
                        new SelectListItem(S["With a missing rule"], MissingOnly, missingOnly),
                    ];
                }),
            },
        });
    }
}
