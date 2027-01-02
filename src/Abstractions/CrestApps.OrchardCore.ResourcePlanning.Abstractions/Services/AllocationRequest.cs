using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// An allocation to book, or the allocation as a change should leave it.
/// </summary>
public sealed record AllocationRequest
{
    /// <summary>Gets or sets the work, or an empty reference.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets the staff member, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the first date.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the last date.</summary>
    public DateOnly EndDate { get; set; }

    /// <summary>Gets or sets the minutes of each working day, or <see langword="null"/>.</summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>Gets or sets the minutes over the range, or <see langword="null"/>.</summary>
    public int? TotalMinutes { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets or sets why a hard booking may take the person over capacity.</summary>
    public string OverrideReason { get; set; }

    /// <summary>Gets or sets a note.</summary>
    public string Notes { get; set; }

    /// <summary>Gets or sets a key that makes booking again return the first booking.</summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets whether the work is given to the person through its source too, such as when a role demand is
    /// filled.
    /// </summary>
    public bool AssignWorkItem { get; set; }
}
