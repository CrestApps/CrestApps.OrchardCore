using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Hours of demand on a person over a range of their dates: an allocation, or scheduled work counted as one.
/// </summary>
public sealed class CapacityDemand
{
    /// <summary>
    /// Gets or sets what the demand is, such as the allocation's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the work the demand is for, or an empty reference.
    /// </summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>
    /// Gets or sets how firmly it is booked.
    /// </summary>
    public AllocationKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the first date.
    /// </summary>
    public DateOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the last date.
    /// </summary>
    public DateOnly End { get; set; }

    /// <summary>
    /// Gets or sets the minutes of each working day in the range, or <see langword="null"/>.
    /// </summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>
    /// Gets or sets the minutes spread over the working days of the range, or <see langword="null"/>.
    /// </summary>
    public int? TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the demand was released; released demand counts for nothing.
    /// </summary>
    public bool Released { get; set; }

    /// <summary>
    /// Gets or sets whether a <see cref="TotalMinutes"/> demand whose range holds no working day is spread over every
    /// date of the range instead of being refused, as scheduled work is.
    /// </summary>
    public bool SpreadOverAnyDay { get; set; }
}
