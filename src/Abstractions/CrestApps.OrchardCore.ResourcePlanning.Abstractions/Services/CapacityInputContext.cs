namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The people whose capacity is worked out, and the range.
/// </summary>
public sealed class CapacityInputContext
{
    /// <summary>
    /// Gets or sets the first date, in each person's own dates.
    /// </summary>
    public DateOnly From { get; set; }

    /// <summary>
    /// Gets or sets the last date.
    /// </summary>
    public DateOnly To { get; set; }

    /// <summary>
    /// Gets or sets an instant before the first date starts in any time zone.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets an instant after the last date ends in any time zone.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets the people.
    /// </summary>
    public IReadOnlyList<CapacityPerson> People { get; set; } = [];
}
