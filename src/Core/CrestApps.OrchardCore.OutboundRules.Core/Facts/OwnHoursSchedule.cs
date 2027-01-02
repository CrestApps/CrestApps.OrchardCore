using CrestApps.OrchardCore.BusinessHours.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// One schedule a contact has to keep.
/// </summary>
public sealed class OwnHoursSchedule
{
    /// <summary>
    /// Gets or sets the schedule's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the hours.
    /// </summary>
    public HoursSchedule Schedule { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the hours are at the person's place instead of in the schedule's own
    /// time zone.
    /// </summary>
    public bool AtPersonsPlace { get; set; }
}
