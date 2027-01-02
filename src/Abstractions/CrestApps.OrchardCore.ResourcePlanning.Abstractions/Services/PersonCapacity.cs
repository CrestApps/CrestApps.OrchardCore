using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A person's capacity and demand over a range of their dates.
/// </summary>
public sealed class PersonCapacity
{
    /// <summary>
    /// Gets or sets the staff member.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the person's user, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the person's time zone.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the person's utilization target, in percent.
    /// </summary>
    public int UtilizationTargetPercent { get; set; }

    /// <summary>
    /// Gets or sets the dates, or why the person's input was refused.
    /// </summary>
    public CapacityResult Result { get; set; }

    /// <summary>
    /// Gets or sets the demand counted: allocations and the scheduled work no allocation covers.
    /// </summary>
    public IReadOnlyList<CapacityDemand> Demands { get; set; } = [];

    /// <summary>
    /// Gets or sets the scheduled work assigned to the person in the range, masked where the viewer may not see it.
    /// </summary>
    public IReadOnlyList<WorkItemSummary> WorkItems { get; set; } = [];
}
