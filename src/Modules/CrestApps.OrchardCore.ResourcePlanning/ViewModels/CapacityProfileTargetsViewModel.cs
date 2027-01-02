namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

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
