using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// Finds pay that went out without its taxes, or whose taxes a changed rule makes different, and records what the
/// employer decides about it.
/// </summary>
[Admin]
[ConfirmPassword]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class MissingTaxesController : Controller
{
    private readonly IMissingTaxService _missing;
    private readonly IEmployerManager _employers;
    private readonly IPayRunManager _runs;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollEmployerPicker _picker;
    private readonly PayrollNames _names;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="MissingTaxesController"/> class.
    /// </summary>
    /// <param name="missing">Finds the differences and records the choices.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="runs">The pay runs, for the open ones.</param>
    /// <param name="scope">Says which employers a user may work with.</param>
    /// <param name="picker">The employer the page is about.</param>
    /// <param name="names">The names the page shows.</param>
    /// <param name="localClock">The site's clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public MissingTaxesController(
        IMissingTaxService missing,
        IEmployerManager employers,
        IPayRunManager runs,
        IPayrollScopeService scope,
        PayrollEmployerPicker picker,
        PayrollNames names,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<MissingTaxesController> htmlLocalizer)
    {
        _missing = missing;
        _employers = employers;
        _runs = runs;
        _scope = scope;
        _picker = picker;
        _names = names;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the pay of a period whose taxes differ. Without a period it covers the open review, or the year so far.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first pay date.</param>
    /// <param name="to">The last pay date.</param>
    /// <returns>The page.</returns>
    [Admin("payroll/missing-taxes", "PayrollMissingTaxes")]
    public async Task<IActionResult> Index(string employerId, DateOnly? from, DateOnly? to)
    {
        var (employers, employer) = await _picker.PickAsync(User, PayrollPermissions.ManagePayrollFilings, employerId, HttpContext.RequestAborted);

        if (employers is null)
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var reviews = employer is null ? [] : await _missing.ListReviewsAsync([employer.ItemId], openOnly: true, HttpContext.RequestAborted);
        var first = from ?? (reviews.Count > 0 ? reviews.Min(review => review.From) : new DateOnly(today.Year, 1, 1));
        // A check covers pay to come that is final already.
        var last = to ?? (reviews.Count > 0 && reviews.Max(review => review.To) is var checkedTo && checkedTo > today ? checkedTo : today);
        var checks = employer is null || last < first ? [] : await _missing.FindAsync(employer, first, last, HttpContext.RequestAborted);
        var open = checks.Count(check => check.IsOpen);

        return View(new MissingTaxesViewModel
        {
            EmployerId = employer?.ItemId,
            From = first,
            To = last,
            EmployerFilter = await _picker.BuildAsync(employers, employer, PayrollEmployerFilterDisplayTypes.Field),
            Checks = checks,
            List = new AdminListContext<PayTaxCheck> { Source = checks },
            Reviews = reviews,
            Choice = open == 0 ? null : new MissingTaxChoiceViewModel
            {
                EmployerId = employer.ItemId,
                From = first,
                To = last,
                Count = open,
                EmployerOnly = checks.Where(check => check.IsOpen).All(check => check.IsOfEmployerOnly),
                Runs = await RunsAsync(employer.ItemId, checks.Where(check => check.IsOpen).Max(check => check.PayDate)),
            },
        });
    }

    /// <summary>
    /// Shows one pay, tax by tax.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="id">The statement.</param>
    /// <param name="payDate">Its pay date.</param>
    /// <returns>The page.</returns>
    [Admin("payroll/missing-taxes/{employerId}/{id}/{payDate}", "PayrollMissingTaxesDetails")]
    public async Task<IActionResult> Details(string employerId, string id, DateOnly payDate)
    {
        if (string.IsNullOrEmpty(employerId) || await _employers.FindByIdAsync(employerId) is not { } employer)
        {
            return NotFound();
        }

        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employer.ItemId))
        {
            return Forbid();
        }

        if ((await _missing.FindAsync(employer, payDate, payDate, HttpContext.RequestAborted)).FirstOrDefault(check => check.StatementId == id) is not { } check)
        {
            await _notifier.InformationAsync(H["The taxes of this pay are what the rules come to: nothing is missing."]);

            return RedirectToAction(nameof(Index), new { employerId });
        }

        return View(new MissingTaxDetailsViewModel
        {
            Check = check,
            Decisions = [.. (await _missing.ListReviewsAsync([employer.ItemId], openOnly: false, HttpContext.RequestAborted))
                .SelectMany(review => review.Decisions)
                .Where(decision => decision.StatementIds.Contains(id))
                .DistinctBy(decision => decision.Utc)
                .OrderBy(decision => decision.Utc)],
            Choice = !check.IsOpen ? null : new MissingTaxChoiceViewModel
            {
                EmployerId = employer.ItemId,
                StatementId = check.StatementId,
                From = check.PayDate,
                To = check.PayDate,
                Count = 1,
                EmployerOnly = check.IsOfEmployerOnly,
                Runs = await RunsAsync(employer.ItemId, check.PayDate),
            },
        });
    }

    /// <summary>
    /// Does what the employer chose, for one pay or every open one of a period.
    /// </summary>
    /// <param name="model">The choice.</param>
    /// <returns>The pay run that records it, or the list.</returns>
    [HttpPost]
    [Admin("payroll/missing-taxes/decide", "PayrollMissingTaxesDecide")]
    public async Task<IActionResult> Decide([Bind(Prefix = nameof(MissingTaxesViewModel.Choice))] MissingTaxChoiceViewModel model)
    {
        if (string.IsNullOrEmpty(model?.EmployerId) || await _employers.FindByIdAsync(model.EmployerId) is not { } employer)
        {
            return NotFound();
        }

        // Recording taxes prepares a pay run; leaving them doesn't.
        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employer.ItemId)
            || !await _scope.AuthorizeAsync(User, model.Choice == PayTaxChoice.Leave ? PayrollPermissions.ManagePayrollFilings : PayrollPermissions.PreparePayRuns, employer.ItemId))
        {
            return Forbid();
        }

        var result = await _missing.DecideAsync(employer, new PayTaxCorrection
        {
            StatementIds = string.IsNullOrEmpty(model.StatementId)
                ? [.. (await _missing.FindAsync(employer, model.From, model.To, HttpContext.RequestAborted)).Where(check => check.IsOpen).Select(check => check.StatementId)]
                : [model.StatementId],
            Choice = model.Choice,
            Pays = model.Pays,
            RunId = model.RunId,
            Note = model.Note,
        }, User, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);

            return string.IsNullOrEmpty(model.StatementId)
                ? RedirectToAction(nameof(Index), new { employerId = employer.ItemId, from = Day(model.From), to = Day(model.To) })
                : RedirectToAction(nameof(Details), new { employerId = employer.ItemId, id = model.StatementId, payDate = Day(model.From) });
        }

        foreach (var warning in result.Warnings)
        {
            await _notifier.WarningAsync(H["{0}", warning]);
        }

        if (result.Run is { } run)
        {
            await _notifier.SuccessAsync(H["The taxes were added to the inputs of the pay run: calculate it, check it and have it approved."]);

            return RedirectToAction("Details", "PayRuns", new { id = run.ItemId });
        }

        await _notifier.SuccessAsync(H["The taxes are left as they are, and the reason is kept."]);

        return RedirectToAction(nameof(Index), new { employerId = employer.ItemId, from = Day(model.From), to = Day(model.To) });
    }

    /// <summary>
    /// Closes a review the employer has looked at.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="id">The review.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [Admin("payroll/missing-taxes/{employerId}/reviews/{id}/close", "PayrollMissingTaxesClose")]
    public async Task<IActionResult> Close(string employerId, string id)
    {
        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employerId))
        {
            return Forbid();
        }

        if ((await _missing.ListReviewsAsync([employerId], openOnly: true, HttpContext.RequestAborted)).FirstOrDefault(review => review.ItemId == id) is { } review)
        {
            await _missing.CloseReviewAsync(review, HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["The check is marked as done."]);
        }

        return RedirectToAction(nameof(Index), new { employerId });
    }

    private async Task<List<SelectListItem>> RunsAsync(string employerId, DateOnly paidFrom)
        => [.. (await _runs.ListByEmployersAsync([employerId], HttpContext.RequestAborted))
            .Where(run => run.IsOpen && run.PayDate >= paidFrom)
            .OrderBy(run => run.PayDate)
            .Select(run => new SelectListItem(_names.Run(run) + " · " + run.PayDate.ToString("d", System.Globalization.CultureInfo.CurrentCulture), run.ItemId))];

    private static string Day(DateOnly day)
        => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
