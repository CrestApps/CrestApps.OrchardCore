using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A piece of work that needs a work role.
/// </summary>
public sealed class BoardRoleDemand
{
    /// <summary>Gets or sets the work, or an empty reference for a booking of the role without work.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets its number and title, or <see langword="null"/> when masked.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its address, or <see langword="null"/> when masked.</summary>
    public string Url { get; set; }

    /// <summary>Gets or sets its first date.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets its last date.</summary>
    public DateOnly End { get; set; }

    /// <summary>Gets or sets the minutes it needs.</summary>
    public int Minutes { get; set; }

    /// <summary>Gets or sets the booking of the role, or <see langword="null"/> for a role demand of a source.</summary>
    public string AllocationId { get; set; }
}
