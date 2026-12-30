using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// What people see for each deposit schedule.
/// </summary>
public sealed class DepositScheduleNames
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DepositScheduleNames"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DepositScheduleNames(IStringLocalizer<DepositScheduleNames> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the schedules to choose from.
    /// </summary>
    /// <returns>The items of a list.</returns>
    public List<SelectListItem> Options()
        =>
        [
            new(S["Monthly"], DepositSchedules.Monthly),
            new(S["Semi-weekly (US)"], DepositSchedules.SemiWeekly),
            new(S["Quarterly"], DepositSchedules.Quarterly),
            new(S["Quarterly, by the 15th (Canada)"], DepositSchedules.QuarterlyMidMonth),
            new(S["Twice a month"], DepositSchedules.TwiceMonthly),
            new(S["Four times a month"], DepositSchedules.FourTimesMonthly),
            new(S["Eight times a month (Delaware)"], DepositSchedules.EighthMonthly),
            new(S["Weekly"], DepositSchedules.Weekly),
            new(S["Monthly, by the 20th day (Indiana)"], DepositSchedules.EarlyMonthly),
            new(S["Within 3 working days after a payroll"], DepositSchedules.WithinThreeDays),
            new(S["Within 5 working days after a payroll"], DepositSchedules.WithinFiveDays),
            new(S["With each federal deposit"], DepositSchedules.Federal),
            new(S["Once a year"], DepositSchedules.Annual),
        ];

    /// <summary>
    /// Gets the name of a schedule.
    /// </summary>
    /// <param name="schedule">The schedule (<see cref="DepositSchedules"/>).</param>
    /// <returns>The name, or the stored value of a schedule that isn't one of them.</returns>
    public string Get(string schedule)
        => Options().Find(option => string.Equals(option.Value, schedule, StringComparison.OrdinalIgnoreCase))?.Text ?? schedule;
}
