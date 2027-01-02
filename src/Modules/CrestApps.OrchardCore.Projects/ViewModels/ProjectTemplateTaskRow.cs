namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A task row of the template editor. A template names work roles, never people.
/// </summary>
public class ProjectTemplateTaskRow
{
    /// <summary>Gets or sets the task's id in the template; empty for a new row.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the title; a row without one is left out.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the duration in working hours; 0 is a milestone.</summary>
    public decimal DurationHours { get; set; }

    /// <summary>Gets or sets the estimated effort in hours.</summary>
    public decimal EstimateHours { get; set; }

    /// <summary>Gets or sets whether an achieved milestone bills its agreement milestone.</summary>
    public bool BillingTrigger { get; set; }
}
