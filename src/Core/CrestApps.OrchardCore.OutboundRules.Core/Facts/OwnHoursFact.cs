namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// The business hours schedules a contact has to keep besides the law's: the site's calling hours and the calendar its
/// work follows. They can only make the hours narrower.
/// </summary>
public sealed class OwnHoursFact
{
    /// <summary>
    /// Gets or sets the schedules.
    /// </summary>
    public OwnHoursSchedule[] Schedules { get; set; } = [];
}
