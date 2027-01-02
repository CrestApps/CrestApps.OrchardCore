using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;

/// <summary>
/// Maps an allocation to the columns the board, the lists, the capacity service and the data set read (plan M12 K).
/// </summary>
public sealed class AllocationIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the staff member, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the kind of the work.</summary>
    public string WorkItemKind { get; set; }

    /// <summary>Gets or sets the id of the work.</summary>
    public string WorkItemId { get; set; }

    /// <summary>Gets or sets the first date, at midnight UTC.</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Gets or sets the last date, at midnight UTC.</summary>
    public DateTime EndDate { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets whether it still books time.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets whether a change of capacity took the person over it on a date of the allocation.</summary>
    public bool Conflict { get; set; }

    /// <summary>Gets or sets the key that makes booking again return it.</summary>
    public string IdempotencyKey { get; set; }

    /// <summary>Gets or sets when it was booked, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }
}
