using System.Globalization;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Controllers;

/// <summary>
/// The people hired, with the day the state wants each reported by, and what its form asks for. A person reports them on
/// the state's site and marks them here.
/// </summary>
[Admin]
[Feature(PayrollConstants.Features.Payroll)]
public sealed class NewHiresController : Controller
{
    // The list opens on the last months: every state's day to report has passed long before.
    private const int DaysShown = 90;

    private readonly INewHireService _newHires;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollEmployerPicker _picker;
    private readonly IEnumerable<IAddressFormatter> _addressFormatters;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHiresController"/> class.
    /// </summary>
    /// <param name="newHires">Finds the hires and keeps the reports.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="scope">Says which employers a user may work with.</param>
    /// <param name="picker">The employer the page is about.</param>
    /// <param name="addressFormatters">Writes addresses, when the site has Addresses.</param>
    /// <param name="localClock">The site's clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NewHiresController(
        INewHireService newHires,
        IEmployerManager employers,
        IPayrollScopeService scope,
        PayrollEmployerPicker picker,
        IEnumerable<IAddressFormatter> addressFormatters,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<NewHiresController> htmlLocalizer,
        IStringLocalizer<NewHiresController> stringLocalizer)
    {
        _newHires = newHires;
        _employers = employers;
        _scope = scope;
        _picker = picker;
        _addressFormatters = addressFormatters;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the hires of a period.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="from">The first hire date.</param>
    /// <param name="to">The last hire date.</param>
    /// <returns>The page.</returns>
    [Admin("payroll/new-hires", "PayrollNewHires")]
    public async Task<IActionResult> Index(string employerId, DateOnly? from, DateOnly? to)
    {
        var (employers, employer) = await _picker.PickAsync(User, PayrollPermissions.ManagePayrollFilings, employerId, HttpContext.RequestAborted);

        if (employers is null)
        {
            return Forbid();
        }

        var today = await TodayAsync();
        var last = to ?? today;

        // A day no hire can have is the first or last one a calendar holds.
        var first = from ?? (last.DayNumber > DaysShown ? last.AddDays(-DaysShown) : DateOnly.MinValue);
        var found = employer is null || last < first ? new NewHireList() : await _newHires.ListHiredAsync(employer, first, last, HttpContext.RequestAborted);

        return View(new NewHiresViewModel
        {
            EmployerId = employer?.ItemId,
            From = first,
            To = last,
            EmployerFilter = await _picker.BuildAsync(employers, employer, PayrollEmployerFilterDisplayTypes.Field),
            WithoutHireDate = found.WithoutHireDate,
            List = new AdminListContext<NewHireRow>
            {
                // The ones still to report come first, by their day.
                Source = [.. found.Hires
                    .OrderBy(hire => hire.Report is not null)
                    .ThenBy(hire => hire.DueDate ?? hire.HiredOn)
                    .Select(hire => new NewHireRow { Hire = hire, Overdue = hire.Report is null && hire.DueDate < today })],
            },
        });
    }

    /// <summary>
    /// Shows a hire with what the state's form asks for.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="id">The pay profile.</param>
    /// <param name="hiredOn">The hire date.</param>
    /// <returns>The page.</returns>
    [ConfirmPassword]
    [Admin("payroll/new-hires/{employerId}/{id}/{hiredOn}", "PayrollNewHiresDetails")]
    public async Task<IActionResult> Details(string employerId, string id, DateOnly hiredOn)
    {
        var (employer, hire, refused) = await FindAsync(employerId, id, hiredOn);

        return refused ?? View(await ModelAsync(employer, hire, new NewHireDetailsViewModel
        {
            ReportedOn = hire.Report?.ReportedOn ?? await TodayAsync(),
            Reference = hire.Report?.Reference,
        }));
    }

    /// <summary>
    /// Marks a hire as reported by hand.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="id">The pay profile.</param>
    /// <param name="hiredOn">The hire date.</param>
    /// <param name="model">The day and the confirmation number.</param>
    /// <returns>The list.</returns>
    [HttpPost]
    [ConfirmPassword]
    [ActionName(nameof(Details))]
    [Admin("payroll/new-hires/{employerId}/{id}/{hiredOn}", "PayrollNewHiresDetails")]
    public async Task<IActionResult> DetailsPost(string employerId, string id, DateOnly hiredOn, NewHireDetailsViewModel model)
    {
        var (employer, hire, refused) = await FindAsync(employerId, id, hiredOn);

        if (refused is not null)
        {
            return refused;
        }

        if (model.ReportedOn is null)
        {
            ModelState.AddModelError(nameof(model.ReportedOn), S["Enter the day you reported the hire."]);
        }
        else if (model.ReportedOn < hiredOn || model.ReportedOn > await TodayAsync())
        {
            ModelState.AddModelError(nameof(model.ReportedOn), S["Enter a day from the hire date to today."]);
        }

        if (model.Reference?.Trim().Length > NewHireReport.LongestReference)
        {
            ModelState.AddModelError(nameof(model.Reference), S["Keep the confirmation number to {0} characters.", NewHireReport.LongestReference]);
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Details), await ModelAsync(employer, hire, model));
        }

        await _newHires.MarkReportedAsync(hire, model.ReportedOn, model.Reference, User, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The hire of {0} is marked as reported.", hire.Name]);

        return RedirectToAction(nameof(Index), new { employerId });
    }

    /// <summary>
    /// Takes the mark back, for one made by mistake.
    /// </summary>
    /// <param name="employerId">The employer.</param>
    /// <param name="id">The pay profile.</param>
    /// <param name="hiredOn">The hire date.</param>
    /// <returns>The hire.</returns>
    [HttpPost]
    [ConfirmPassword]
    [Admin("payroll/new-hires/not-reported/{employerId}/{id}/{hiredOn}", "PayrollNewHiresNotReported")]
    public async Task<IActionResult> NotReported(string employerId, string id, DateOnly hiredOn)
    {
        var (_, hire, refused) = await FindAsync(employerId, id, hiredOn);

        if (refused is not null)
        {
            return refused;
        }

        await _newHires.MarkReportedAsync(hire, null, null, User, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The hire of {0} is no longer marked as reported.", hire.Name]);

        return RedirectToAction(nameof(Details), new { employerId, id, hiredOn = hiredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private async Task<(Employer Employer, NewHire Hire, IActionResult Refused)> FindAsync(string employerId, string id, DateOnly hiredOn)
    {
        if (string.IsNullOrEmpty(employerId) || await _employers.FindByIdAsync(employerId) is not { } employer)
        {
            return (null, null, NotFound());
        }

        if (!await _scope.AuthorizeAsync(User, PayrollPermissions.ManagePayrollFilings, employer.ItemId))
        {
            return (null, null, Forbid());
        }

        return (await _newHires.ListHiredAsync(employer, hiredOn, hiredOn, HttpContext.RequestAborted)).Hires.FirstOrDefault(hire => hire.Profile.ItemId == id) is { } hire
            ? (employer, hire, null)
            : (null, null, NotFound());
    }

    private async Task<NewHireDetailsViewModel> ModelAsync(Employer employer, NewHire hire, NewHireDetailsViewModel model)
    {
        var seesTaxIds = await _scope.AuthorizeAsync(User, PayrollPermissions.ViewTaxIds, employer.ItemId);

        model.Hire = hire;
        model.EmployerName = employer.PrintedName;
        // The number is on the company, or only on its registration with the IRS.
        model.EmployerTaxId = string.IsNullOrWhiteSpace(employer.TaxId)
            ? employer.Registrations.FirstOrDefault(registration => string.Equals(registration.Jurisdiction, "US", StringComparison.OrdinalIgnoreCase))?.AccountId
            : employer.TaxId;
        model.EmployerAddress = await LinesAsync(employer.Address);
        model.Address = await LinesAsync(hire.Profile.HomeAddress);
        model.TaxIdHint = seesTaxIds ? hire.Profile.TaxId?.Hint : null;
        model.CanRevealTaxId = seesTaxIds && hire.Profile.TaxId?.HasValue == true;

        return model;
    }

    private async Task<IReadOnlyList<string>> LinesAsync(Address address)
        => address is not null && _addressFormatters.FirstOrDefault() is { } formatter ? await formatter.GetLinesAsync(address) : [];
}
