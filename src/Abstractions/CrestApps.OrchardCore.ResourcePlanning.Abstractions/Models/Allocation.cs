using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Whether an allocation still books time.
/// </summary>
public enum AllocationStatus
{
    /// <summary>It books time.</summary>
    Active,

    /// <summary>Released: by a person, or because its work was cancelled or done. It books nothing.</summary>
    Released,
}

/// <summary>
/// Hours of a person or a work role booked for a piece of work over a range of the person's dates (plan M12 E): soft
/// (tentative) or hard (confirmed). A hard booking over the person's capacity needs a reason and the
/// <see cref="ResourcePlanningPermissions.OverrideOverallocation"/> permission. The aggregate changes only through
/// <see cref="Services.IAllocationService"/>, under the person's lock.
/// </summary>
public sealed class Allocation : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the work the hours are for, or an empty reference for time held without work yet.
    /// </summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>
    /// Gets or sets the staff member booked, or <see langword="null"/> for a booking of a work role nobody fills yet.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the work role the hours need, or <see langword="null"/>.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the first date, in the person's own dates.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last date.
    /// </summary>
    public DateOnly EndDate { get; set; }

    /// <summary>
    /// Gets or sets the minutes of each working day of the range, or <see langword="null"/>.
    /// </summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>
    /// Gets or sets the minutes spread over the working days of the range, or <see langword="null"/>.
    /// </summary>
    public int? TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets how firmly the hours are booked.
    /// </summary>
    public AllocationKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether the allocation still books time.
    /// </summary>
    public AllocationStatus Status { get; set; }

    /// <summary>
    /// Gets or sets a note for the person and their manager.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets why a hard booking was allowed over the person's capacity.
    /// </summary>
    public string OverrideReason { get; set; }

    /// <summary>
    /// Gets or sets who allowed it.
    /// </summary>
    public string OverriddenBy { get; set; }

    /// <summary>
    /// Gets or sets whether a later change (approved time off, an absence) took the person over capacity on a date of the
    /// allocation, which a planner should look at.
    /// </summary>
    public bool Conflict { get; set; }

    /// <summary>
    /// Gets or sets when the conflict was found, in UTC.
    /// </summary>
    public DateTime? ConflictUtc { get; set; }

    /// <summary>
    /// Gets or sets when the allocation was released, in UTC.
    /// </summary>
    public DateTime? ReleasedUtc { get; set; }

    /// <summary>
    /// Gets or sets who or what released it.
    /// </summary>
    public string ReleasedBy { get; set; }

    /// <summary>
    /// Gets or sets why it was released.
    /// </summary>
    public string ReleaseReason { get; set; }

    /// <summary>
    /// Gets or sets the key that makes booking it again return it instead of booking twice, or <see langword="null"/>.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }

    /// <summary>
    /// Gets the allocation as demand on its person.
    /// </summary>
    /// <returns>The demand.</returns>
    public CapacityDemand ToDemand()
        => new()
        {
            Id = ItemId,
            WorkItem = WorkItem,
            Kind = Kind,
            Start = StartDate,
            End = EndDate,
            MinutesPerDay = MinutesPerDay,
            TotalMinutes = TotalMinutes,
            Released = Status == AllocationStatus.Released,
        };
}
