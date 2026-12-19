using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// The person a capacity profile is for.
/// </summary>
public class CapacityProfilePersonViewModel
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }
}

/// <summary>
/// The working time of a capacity profile, in hours.
/// </summary>
public class CapacityProfileWorkingTimeViewModel
{
    /// <summary>Gets or sets where the working time comes from.</summary>
    public CapacitySourceKind Source { get; set; }

    /// <summary>Gets or sets whether the contract is given by the day (else by the week).</summary>
    public bool ByDay { get; set; } = true;

    /// <summary>Gets or sets the hours of a work day.</summary>
    public decimal? HoursPerDay { get; set; }

    /// <summary>Gets or sets the hours of a week.</summary>
    public decimal? HoursPerWeek { get; set; }

    /// <summary>Gets or sets the work days.</summary>
    public List<DayOfWeek> WorkDays { get; set; } = [];

    /// <summary>Gets or sets the shifts of a shift pattern, with empty rows to add more.</summary>
    public List<CapacityShiftRowViewModel> Shifts { get; set; } = [];

    /// <summary>Gets or sets the person's contracted hours a week from Staff, shown as a hint.</summary>
    [BindNever]
    public decimal? StaffContractedHours { get; set; }
}

/// <summary>
/// A shift of a shift pattern.
/// </summary>
public class CapacityShiftRowViewModel
{
    /// <summary>Gets or sets the days it starts on.</summary>
    public List<DayOfWeek> Days { get; set; } = [];

    /// <summary>Gets or sets the start.</summary>
    public TimeOnly? Start { get; set; }

    /// <summary>Gets or sets the end; one not after the start ends the next day.</summary>
    public TimeOnly? End { get; set; }

    /// <summary>Gets or sets the unpaid break, in minutes.</summary>
    public int BreakMinutes { get; set; }
}

/// <summary>
/// The holidays and utilization target of a capacity profile.
/// </summary>
public class CapacityProfileTargetsViewModel
{
    /// <summary>Gets or sets the Business Hours schedule whose closed dates are holidays.</summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>Gets or sets the utilization target, in percent.</summary>
    public int? UtilizationTargetPercent { get; set; }
}

/// <summary>
/// The site's resource planning defaults.
/// </summary>
public class ResourcePlanningSettingsViewModel
{
    /// <summary>Gets or sets the hours of a default work day.</summary>
    public decimal DefaultHoursPerDay { get; set; }

    /// <summary>Gets or sets the default work days.</summary>
    public List<DayOfWeek> DefaultWorkDays { get; set; } = [];

    /// <summary>Gets or sets the Business Hours schedule whose closed dates are everybody's holidays.</summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>Gets or sets the default utilization target, in percent.</summary>
    public int DefaultUtilizationTargetPercent { get; set; }
}

/// <summary>
/// The days of the week, Monday first, for the day checkboxes.
/// </summary>
public static class WeekDays
{
    /// <summary>
    /// Gets the days of the week, Monday first.
    /// </summary>
    public static IReadOnlyList<DayOfWeek> MondayFirst { get; } = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
}

/// <summary>
/// One row of a capacity profile's shift pattern, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record CapacityShiftRowEditor(string Prefix, string Key, CapacityShiftRowViewModel Row, CapacityProfileWorkingTimeViewModel Editor);
