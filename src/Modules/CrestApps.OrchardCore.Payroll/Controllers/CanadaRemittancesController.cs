using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// The figures to enter on a remittance to the CRA or Revenu Québec, for one remitting period.
/// </summary>
[Feature(PayrollConstants.Features.Canada)]
public sealed class CanadaRemittancesController : Controller
{
    private readonly ITaxLiabilityService _liabilities;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;
    private readonly PayStatementStore _statements;
    private readonly DepositScheduleNames _schedules;
    private readonly ITaxAgencyManager _agencies;

    /// <summary>
    /// Initializes a new instance of the <see cref="CanadaRemittancesController"/> class.
    /// </summary>
    /// <param name="liabilities">The tax liabilities.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="scope">The employers a person may see.</param>
    /// <param name="statements">The pay statements.</param>
    /// <param name="schedules">The names of the deposit schedules.</param>
    /// <param name="agencies">The tax agencies, for the employer levies that aren't part of a remittance.</param>
    public CanadaRemittancesController(ITaxLiabilityService liabilities, IEmployerManager employers, IPayrollScopeService scope, PayStatementStore statements, DepositScheduleNames schedules, ITaxAgencyManager agencies)
    {
        _liabilities = liabilities;
        _employers = employers;
        _scope = scope;
        _statements = statements;
        _schedules = schedules;
        _agencies = agencies;
    }

    [ConfirmPassword]
    [Admin("payroll/liabilities/canada-remittance", "PayrollCanadaRemittance")]
    public async Task<IActionResult> Details(string employerId, int year, string period)
    {
        if (string.IsNullOrEmpty(employerId) || year is < 1 or > 9998 || await _employers.FindByIdAsync(employerId) is not { } employer)
        {
            return NotFound();
        }

        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employer.ItemId))
        {
            return Forbid();
        }

        var liability = await _liabilities.FindAsync(employer.ItemId, year, period, HttpContext.RequestAborted);

        if (!CanadaRemittances.Has(liability))
        {
            return NotFound();
        }

        return View(new CanadaRemittanceViewModel
        {
            Employer = employer,
            Period = liability,
            Remittance = CanadaRemittances.Of(liability.Jurisdiction, await _statements.ListByTaxDayAsync(employer.ItemId, liability.PeriodStart, liability.PeriodEnd, HttpContext.RequestAborted), CanadaLevies.TaxCodes(await _agencies.ListLeviesAsync(HttpContext.RequestAborted))),
            Account = employer.Registrations.FirstOrDefault(registration => string.Equals(registration.Jurisdiction, liability.Jurisdiction, StringComparison.OrdinalIgnoreCase))?.AccountId,
            Schedule = _schedules.Get(liability.Schedule),
            Year = year,
        });
    }
}
