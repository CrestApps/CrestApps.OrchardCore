namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>PATCH api/projects/v1/projects/{projectId}</c>. A value left out (null) is kept; an empty text clears
/// an optional value. A status goes through the project's life cycle, and Closed takes the close checks.
/// </summary>
public sealed class ProjectApiUpdateRequest
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string TypeId { get; set; }

    public string AccountId { get; set; }

    public string StartDate { get; set; }

    public string TargetEndDate { get; set; }

    public string HoursScheduleId { get; set; }

    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets the people on the project; replaces the team when given.
    /// </summary>
    public List<ProjectApiMember> Team { get; set; }

    public string AgreementId { get; set; }

    public string Currency { get; set; }

    public string BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the health: Green, Amber or Red.
    /// </summary>
    public string Health { get; set; }

    public string HealthComment { get; set; }

    /// <summary>
    /// Gets or sets the status to move to: Planning, Active, OnHold, Completed, Closed or Cancelled.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets why a project closes although something keeps it from closing.
    /// </summary>
    public string CloseOverrideReason { get; set; }
}
