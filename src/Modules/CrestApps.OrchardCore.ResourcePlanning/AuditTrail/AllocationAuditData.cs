namespace CrestApps.OrchardCore.ResourcePlanning.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of an allocation event.
/// </summary>
public sealed class AllocationAuditData
{
    /// <summary>Gets or sets the work the hours are booked for.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets the person booked, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role booked.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the first day.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly EndDate { get; set; }

    /// <summary>Gets or sets the minutes a day, or the total minutes, booked.</summary>
    public string Minutes { get; set; }

    /// <summary>Gets or sets soft or hard.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets what changed, the over-capacity reason, or the release's reason.</summary>
    public string Detail { get; set; }
}
