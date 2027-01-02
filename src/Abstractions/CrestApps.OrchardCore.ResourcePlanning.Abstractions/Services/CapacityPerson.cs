using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A person whose capacity is worked out, and the input sources add to.
/// </summary>
public sealed class CapacityPerson
{
    /// <summary>
    /// Gets or sets the staff member.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets their user, or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets where their working time comes from.
    /// </summary>
    public CapacitySourceKind Source { get; set; }

    /// <summary>
    /// Gets or sets the Business Hours schedule whose closed dates are their holidays, or <see langword="null"/>.
    /// </summary>
    public string HolidayScheduleId { get; set; }

    /// <summary>
    /// Gets or sets their input.
    /// </summary>
    public CapacityInput Input { get; set; } = new();
}
