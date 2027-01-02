namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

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
