using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// A piece of work on the board, as the viewer may see it.
/// </summary>
public sealed class BoardItem
{
    /// <summary>Gets or sets the work, or an empty reference for time held without work.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets what the viewer may read of it: its number and title, or <see langword="null"/> when masked.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets its address, or <see langword="null"/> when masked.</summary>
    public string Url { get; set; }

    /// <summary>Gets or sets the allocation behind it, or <see langword="null"/> for scheduled work.</summary>
    public string AllocationId { get; set; }

    /// <summary>Gets or sets how firmly it is booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets whether the viewer may not see what it is: it shows as busy.</summary>
    public bool Masked => Title is null;
}
