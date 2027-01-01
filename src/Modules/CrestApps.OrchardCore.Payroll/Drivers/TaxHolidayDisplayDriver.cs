using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the legal holidays that move a tax deposit.
/// </summary>
internal sealed class TaxHolidayDisplayDriver : DisplayDriver<TaxHoliday>
{
    private static readonly LocalizationSource _holidaySource = LocalizationSource.Create<TaxHolidayDisplayDriver>("Holiday");

    internal readonly IStringLocalizer S;

    public TaxHolidayDisplayDriver(IStringLocalizer<TaxHolidayDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(TaxHoliday entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Name} {entry.Calendar}".ToLowerInvariant();
        }

        return CombineAsync(
            View("TaxHoliday_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TaxHoliday_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("TaxHoliday_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("TaxHoliday_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(TaxHoliday holiday, BuildEditorContext context)
        => Initialize<TaxHolidayViewModel>("TaxHolidayFields_Edit", model =>
        {
            var names = CultureInfo.CurrentCulture.DateTimeFormat;

            model.Calendar = holiday.Calendar;
            model.Name = holiday.Name;
            model.Month = holiday.Month;
            model.Day = holiday.Day;
            model.Weekday = holiday.Weekday;
            model.Week = holiday.Week;
            model.Observance = holiday.Observance;
            model.EveryYears = holiday.EveryYears;
            model.FirstYear = holiday.FirstYear;
            model.LastYear = holiday.LastYear;
            model.Source = holiday.Source;
            model.SourcePage = holiday.SourcePage;
            model.Months = [.. Enumerable.Range(1, 12).Select(month => new SelectListItem(names.GetMonthName(month), month.ToString(CultureInfo.InvariantCulture)))];
            model.Weekdays = [.. Enum.GetValues<DayOfWeek>().Select(day => new SelectListItem(names.GetDayName(day), day.ToString()))];
            model.Weeks =
            [
                new SelectListItem(S["First"], "1"),
                new SelectListItem(S["Second"], "2"),
                new SelectListItem(S["Third"], "3"),
                new SelectListItem(S["Fourth"], "4"),
                new SelectListItem(S["Last"], TaxHolidayDates.LastWeek.ToString(CultureInfo.InvariantCulture)),
            ];
            model.Observances =
            [
                new SelectListItem(S["On the day itself"], nameof(TaxHolidayObservance.SameDay)),
                new SelectListItem(S["On the nearest weekday"], nameof(TaxHolidayObservance.NearestWeekday)),
                new SelectListItem(S["On the Monday after"], nameof(TaxHolidayObservance.NextWeekday)),
            ];
        }).Location(l => l.Zone("Content", "1").Card(_holidaySource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(TaxHoliday holiday, UpdateEditorContext context)
    {
        var model = new TaxHolidayViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        holiday.Calendar = model.Calendar;
        holiday.Name = model.Name;
        holiday.Month = model.Month;
        holiday.Day = model.Day;
        holiday.Weekday = model.Weekday;
        holiday.Week = model.Weekday is null ? null : model.Week;
        holiday.Observance = model.Observance;
        holiday.EveryYears = model.EveryYears;
        holiday.FirstYear = model.FirstYear;
        holiday.LastYear = model.LastYear;
        holiday.Source = model.Source;
        holiday.SourcePage = model.SourcePage;

        return Edit(holiday, context);
    }
}
