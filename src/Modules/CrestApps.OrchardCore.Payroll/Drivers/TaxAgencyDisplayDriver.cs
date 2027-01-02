using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the agencies payroll taxes are paid to.
/// </summary>
internal sealed class TaxAgencyDisplayDriver : DisplayDriver<TaxAgency>
{
    private static readonly LocalizationSource _agencySource = LocalizationSource.Create<TaxAgencyDisplayDriver>("Agency");
    private static readonly LocalizationSource _depositsSource = LocalizationSource.Create<TaxAgencyDisplayDriver>("Deposits");
    private static readonly LocalizationSource _lookbackSource = LocalizationSource.Create<TaxAgencyDisplayDriver>("Lookback");
    private static readonly LocalizationSource _schedulesSource = LocalizationSource.Create<TaxAgencyDisplayDriver>("Due dates");

    private readonly ITaxHolidayManager _holidays;
    private readonly DepositScheduleNames _schedules;

    internal readonly IStringLocalizer S;

    public TaxAgencyDisplayDriver(ITaxHolidayManager holidays, DepositScheduleNames schedules, IStringLocalizer<TaxAgencyDisplayDriver> stringLocalizer)
    {
        _holidays = holidays;
        _schedules = schedules;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(TaxAgency entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Name} {entry.Jurisdiction} {entry.Code}".ToLowerInvariant();
        }

        return CombineAsync(
            View("TaxAgency_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TaxAgency_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("TaxAgency_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("TaxAgency_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override async Task<IDisplayResult> EditAsync(TaxAgency agency, BuildEditorContext context)
    {
        var calendars = await _holidays.ListCalendarsAsync();

        void Populate(TaxAgencyViewModel model)
        {
            PopulateFields(agency, model);
            PopulateChoices(agency, calendars, model);
        }

        return Combine(
            Initialize<TaxAgencyViewModel>("TaxAgencyFields_Edit", Populate).Location(l => l.Zone("Content", "1").Card(_agencySource, "10")),
            Initialize<TaxAgencyViewModel>("TaxAgencyDeposits_Edit", Populate).Location(l => l.Zone("Content", "2").Card(_depositsSource, "20")),
            Initialize<TaxAgencyViewModel>("TaxAgencySchedules_Edit", Populate).Location(l => l.Zone("Content", "3").Card(_schedulesSource, "30")),
            Initialize<TaxAgencyViewModel>("TaxAgencyLookback_Edit", Populate).Location(l => l.Zone("Content", "4").Card(_lookbackSource, "40")));
    }

    public override async Task<IDisplayResult> UpdateAsync(TaxAgency agency, UpdateEditorContext context)
    {
        var model = new TaxAgencyViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        agency.Name = model.Name;
        agency.Jurisdiction = model.Jurisdiction;
        agency.Code = model.Code;
        agency.Group = model.Group;
        agency.TaxCodes = [.. Split(model.TaxCodes)];
        agency.EmployerLevy = model.EmployerLevy;
        agency.NoDueDate = model.NoDueDate;
        agency.Source = model.Source;
        agency.SourcePage = model.SourcePage;
        agency.DefaultSchedule = model.DefaultSchedule;
        agency.Holidays = model.Holidays;
        agency.MovesToWorkingDay = model.MovesToWorkingDay;
        agency.CutAtQuarterEnd = model.CutAtQuarterEnd;
        agency.NextDayFrom = model.NextDayFrom;
        agency.ScheduleAfterNextDay = model.ScheduleAfterNextDay;
        agency.WithReturnBelow = model.WithReturnBelow;
        agency.YearlyReturn = model.YearlyReturn;
        agency.CarriedUpTo = model.CarriedUpTo;
        agency.Lookback = string.IsNullOrEmpty(model.LookbackPeriod)
            ? null
            : new TaxDepositLookback
            {
                Period = model.LookbackPeriod,
                MonthlyAverage = model.MonthlyAverage,
                Bands = [.. (model.Bands ?? [])
                    .Where(band => !string.IsNullOrEmpty(band.Schedule) || band.UpTo is not null)
                    .Select(band => new TaxDepositLookbackBand { UpTo = band.UpTo, Schedule = band.Schedule })],
            };
        agency.Schedules = ReadSchedules(model, context);

        return await EditAsync(agency, context);
    }

    private static void PopulateFields(TaxAgency agency, TaxAgencyViewModel model)
    {
        model.Name = agency.Name;
        model.Jurisdiction = agency.Jurisdiction;
        model.Code = agency.Code;
        model.Group = agency.Group;
        model.TaxCodes = string.Join(", ", agency.TaxCodes ?? []);
        model.EmployerLevy = agency.EmployerLevy;
        model.NoDueDate = agency.NoDueDate;
        model.Source = agency.Source;
        model.SourcePage = agency.SourcePage;
        model.DefaultSchedule = agency.DefaultSchedule;
        model.Holidays = agency.Holidays;
        model.MovesToWorkingDay = agency.MovesToWorkingDay;
        model.CutAtQuarterEnd = agency.CutAtQuarterEnd;
        model.NextDayFrom = agency.NextDayFrom;
        model.ScheduleAfterNextDay = agency.ScheduleAfterNextDay;
        model.WithReturnBelow = agency.WithReturnBelow;
        model.YearlyReturn = agency.YearlyReturn;
        model.CarriedUpTo = agency.CarriedUpTo;
        model.LookbackPeriod = agency.Lookback?.Period;
        model.MonthlyAverage = agency.Lookback?.MonthlyAverage == true;

        // An empty row at the end of each list, to add to it.
        model.Bands = [.. (agency.Lookback?.Bands ?? []).Select(band => new TaxAgencyBandViewModel { UpTo = band.UpTo, Schedule = band.Schedule }), new TaxAgencyBandViewModel()];
        model.Schedules = [.. (agency.Schedules ?? new Dictionary<string, TaxDepositRule>()).Select(entry => new TaxAgencyScheduleViewModel
        {
            Schedule = entry.Key,
            PartEnds = string.Join(", ", entry.Value.PartEnds),
            WeekEndsOn = entry.Value.WeekEndsOn,
            Above = entry.Value.Above,
            AfterPayrollFrom = entry.Value.AfterPayrollFrom,
            Due =
            [
                .. entry.Value.Due.Select(due => Due(TaxAgencyDueViewModel.Period, due)),
                .. entry.Value.QuarterEndDue is { } quarterEnd ? [Due(TaxAgencyDueViewModel.QuarterEnd, quarterEnd)] : Array.Empty<TaxAgencyDueViewModel>(),
                .. entry.Value.YearEndDue is { } yearEnd ? [Due(TaxAgencyDueViewModel.YearEnd, yearEnd)] : Array.Empty<TaxAgencyDueViewModel>(),
                new TaxAgencyDueViewModel(),
            ],
        }), new TaxAgencyScheduleViewModel { Due = [new TaxAgencyDueViewModel()] }];
    }

    private void PopulateChoices(TaxAgency agency, IReadOnlyList<string> calendars, TaxAgencyViewModel model)
    {
        var names = CultureInfo.CurrentCulture.DateTimeFormat;

        model.Groups =
        [
            new SelectListItem(S["Withholding"], TaxLiabilityGroups.Withholding),
            new SelectListItem(S["Unemployment"], TaxLiabilityGroups.Unemployment),
            new SelectListItem(S["Withholding of farm workers"], TaxLiabilityGroups.FarmWithholding),
            new SelectListItem(S["Withholding from contractors"], TaxLiabilityGroups.NonPayrollWithholding),
        ];
        model.ScheduleNames = _schedules.Options();
        model.Calendars =
        [
            new SelectListItem(S["Saturdays and Sundays only"], TaxHolidays.Weekends),
            new SelectListItem(S["Banking holidays"], TaxHolidays.Banking),
            .. calendars.Select(calendar => new SelectListItem(S["Tax holidays: {0}", calendar], calendar)),
        ];

        // A calendar with no holidays left stays as it is.
        if (TaxHolidayDates.IsCalendar(agency.Holidays) && !calendars.Contains(agency.Holidays, StringComparer.OrdinalIgnoreCase))
        {
            model.Calendars.Add(new SelectListItem(S["{0} (no holidays on record)", agency.Holidays], agency.Holidays));
        }

        model.LookbackPeriods =
        [
            new SelectListItem(S["July to June before the year"], TaxLookbackPeriods.JulyToJune),
            new SelectListItem(S["The second year before"], TaxLookbackPeriods.SecondPrecedingYear),
        ];
        model.Weekdays = [.. Enum.GetValues<DayOfWeek>().Select(day => new SelectListItem(names.GetDayName(day), day.ToString()))];
        model.DueWhen =
        [
            new SelectListItem(S["Each period, or the next part of the month"], TaxAgencyDueViewModel.Period),
            new SelectListItem(S["The last month of a quarter"], TaxAgencyDueViewModel.QuarterEnd),
            new SelectListItem(S["December"], TaxAgencyDueViewModel.YearEnd),
        ];
        model.DueKinds =
        [
            new SelectListItem(S["Day of the month"], nameof(TaxDepositDue.Day)),
            new SelectListItem(S["Last day of the month"], nameof(TaxDepositDue.LastDay)),
            new SelectListItem(S["Days after the period"], nameof(TaxDepositDue.Days)),
            new SelectListItem(S["Working days after the period"], nameof(TaxDepositDue.WorkingDays)),
        ];
    }

    private Dictionary<string, TaxDepositRule> ReadSchedules(TaxAgencyViewModel model, UpdateEditorContext context)
    {
        var schedules = new Dictionary<string, TaxDepositRule>(StringComparer.Ordinal);

        foreach (var row in (model.Schedules ?? []).Where(row => !string.IsNullOrEmpty(row.Schedule)))
        {
            var due = (row.Due ?? []).Where(entry => !string.IsNullOrEmpty(entry.Kind)).ToList();
            var ends = Split(row.PartEnds).Select(text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var day) ? day : (int?)null).ToList();

            if (ends.Contains(null))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(TaxAgencyViewModel.Schedules), S["Enter the days the parts of a month end on as numbers, such as 7, 14, 21."]);
            }

            if (due.Any(entry => entry.Kind != nameof(TaxDepositDue.LastDay) && entry.Number is null))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(TaxAgencyViewModel.Schedules), S["Enter the number of each due date."]);
            }

            var rule = new TaxDepositRule
            {
                PartEnds = [.. ends.OfType<int>()],
                WeekEndsOn = row.WeekEndsOn,
                Above = row.Above,
                AfterPayrollFrom = row.AfterPayrollFrom,
                Due = [.. due.Where(entry => entry.When is null or TaxAgencyDueViewModel.Period).Select(Due)],
                QuarterEndDue = due.Where(entry => entry.When == TaxAgencyDueViewModel.QuarterEnd).Select(Due).FirstOrDefault(),
                YearEndDue = due.Where(entry => entry.When == TaxAgencyDueViewModel.YearEnd).Select(Due).FirstOrDefault(),
            };

            if (!schedules.TryAdd(row.Schedule, rule))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(TaxAgencyViewModel.Schedules), S["The schedule '{0}' is there twice. Keep one.", _schedules.Get(row.Schedule)]);
            }
        }

        return schedules;
    }

    private static TaxAgencyDueViewModel Due(string when, TaxDepositDue due)
        => new()
        {
            When = when,
            Kind = due.WorkingDays is not null ? nameof(TaxDepositDue.WorkingDays)
                : due.Days is not null ? nameof(TaxDepositDue.Days)
                : due.Day is not null ? nameof(TaxDepositDue.Day)
                : nameof(TaxDepositDue.LastDay),
            Number = due.WorkingDays ?? due.Days ?? due.Day,
            Months = due.WorkingDays is null && due.Days is null ? due.Months : null,
        };

    private static TaxDepositDue Due(TaxAgencyDueViewModel row)
        => new()
        {
            Months = row.Months ?? 1,
            Day = row.Kind == nameof(TaxDepositDue.Day) ? row.Number : null,
            LastDay = row.Kind == nameof(TaxDepositDue.LastDay),
            Days = row.Kind == nameof(TaxDepositDue.Days) ? row.Number : null,
            WorkingDays = row.Kind == nameof(TaxDepositDue.WorkingDays) ? row.Number : null,
        };

    private static string[] Split(string text)
        => (text ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
