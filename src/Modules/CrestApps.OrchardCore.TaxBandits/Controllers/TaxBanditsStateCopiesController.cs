using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.TaxBandits.Controllers;

/// <summary>
/// The page that sends one state its copies of the year's Forms W-2. For <c>ManagePayrollFilings</c> per employer, like
/// the filing they come from.
/// </summary>
[Admin]
public sealed class TaxBanditsStateCopiesController : Controller
{
    private readonly IEFilingService _eFiling;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;

    public TaxBanditsStateCopiesController(IEFilingService eFiling, IEmployerManager employers, IPayrollScopeService scope)
    {
        _eFiling = eFiling;
        _employers = employers;
        _scope = scope;
    }

    /// <summary>
    /// Shows the people with an amount of the state and what was sent.
    /// </summary>
    /// <param name="id">The filing with the Forms W-2.</param>
    /// <param name="state">The state's two letters.</param>
    [Admin("payroll/filings/{id}/state-copies/{state}", "TaxBanditsStateCopies")]
    public async Task<IActionResult> Details(string id, string state)
    {
        var targetType = TaxBanditsStateCopies.TargetTypeOf(state?.ToUpperInvariant());

        if ((await _eFiling.FindTargetAsync(targetType, id, HttpContext.RequestAborted))?.Document is not TaxBanditsStateCopies copies)
        {
            return NotFound();
        }

        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, copies.Filing.EmployerId))
        {
            return Forbid();
        }

        return View(new TaxBanditsStateCopiesPageViewModel
        {
            Filing = copies.Filing,
            State = copies.State,
            TargetType = targetType,
            EmployerName = (await _employers.FindByIdAsync(copies.Filing.EmployerId, HttpContext.RequestAborted))?.Name,
            People =
            [
                .. copies.Filing.People
                    .Select(person => (person.Name, Amounts: person.JurisdictionAmounts.Where(amount => (amount.Wages != 0 || amount.Tax != 0) && string.Equals(amount.Region, $"US-{copies.State}", StringComparison.OrdinalIgnoreCase)).ToList()))
                    .Where(person => person.Amounts.Count > 0)
                    .Select(person => (person.Name, person.Amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Wages), person.Amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Tax))),
            ],
        });
    }
}
