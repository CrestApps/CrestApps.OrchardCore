namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The body of <c>POST api/projects/v1/projects</c>: a new project, made from a template when one is named.
/// </summary>
public sealed class ProjectApiCreateRequest
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string TypeId { get; set; }

    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the day the work starts, as yyyy-MM-dd; today in the site's time zone when empty.
    /// </summary>
    public string StartDate { get; set; }

    /// <summary>
    /// Gets or sets the day the work should be done by, as yyyy-MM-dd.
    /// </summary>
    public string TargetEndDate { get; set; }

    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the user who manages the project; the caller when empty.
    /// </summary>
    public string ManagerUserId { get; set; }

    public List<ProjectApiMember> Team { get; set; }

    public string AgreementId { get; set; }

    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the project is billed: TimeAndMaterials, FixedPrice, Retainer or NonBillable.
    /// </summary>
    public string BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the template the project is made from, with its phases, tasks and budget (Project Templates).
    /// </summary>
    public string TemplateId { get; set; }
}
