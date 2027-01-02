namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// The settings of the Resource Planning tasks; each task uses the ones it has.
/// </summary>
public class ResourcePlanningTaskViewModel
{
    /// <summary>Gets or sets a staff member, by id.</summary>
    public string StaffMember { get; set; }

    /// <summary>Gets or sets a number of hours.</summary>
    public string Hours { get; set; }

    /// <summary>Gets or sets whether hours are per day or per week: Day or Week.</summary>
    public string Per { get; set; }

    /// <summary>Gets or sets a work item, as Kind:Id.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets a work role, by id.</summary>
    public string WorkRole { get; set; }

    /// <summary>Gets or sets an allocation, by id.</summary>
    public string Allocation { get; set; }

    /// <summary>Gets or sets a kind: Soft or Hard.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets a first day, yyyy-MM-dd.</summary>
    public string StartDate { get; set; }

    /// <summary>Gets or sets a last day, yyyy-MM-dd.</summary>
    public string EndDate { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }
}
