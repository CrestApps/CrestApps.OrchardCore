using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Makes a ticket a change: a ticket type that carries this part is a change type (plan M07). Its state moves through
/// the change life cycle, which keeps the ticket's status in step; its affected configuration items are the assets it
/// is linked to with the <c>AffectsAsset</c> link kind.
/// </summary>
public sealed class ChangePart : ContentPart
{
    /// <summary>
    /// Gets or sets the type: standard (pre-approved, from a template), normal (approved by its CAB first) or emergency
    /// (implemented at once, approved after).
    /// </summary>
    public ChangeType Type { get; set; } = ChangeType.Normal;

    /// <summary>
    /// Gets or sets where the change is in its life.
    /// </summary>
    public ChangeState State { get; set; }

    /// <summary>
    /// Gets or sets the risk, scored from the questionnaire when it is submitted.
    /// </summary>
    public ChangeRisk Risk { get; set; }

    /// <summary>
    /// Gets or sets the questionnaire's score.
    /// </summary>
    public int RiskScore { get; set; }

    /// <summary>
    /// Gets or sets the answers to the risk questionnaire, by question key.
    /// </summary>
    public Dictionary<string, string> RiskAnswers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets what the change touches and who notices it.
    /// </summary>
    public string Impact { get; set; }

    /// <summary>
    /// Gets or sets why the change is made.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets how it is carried out.
    /// </summary>
    public string ImplementationPlan { get; set; }

    /// <summary>
    /// Gets or sets how it is undone if it fails.
    /// </summary>
    public string BackoutPlan { get; set; }

    /// <summary>
    /// Gets or sets how it is checked.
    /// </summary>
    public string TestPlan { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to start, in UTC.
    /// </summary>
    public DateTime? PlannedStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when it is planned to end, in UTC.
    /// </summary>
    public DateTime? PlannedEndUtc { get; set; }

    /// <summary>
    /// Gets or sets when the work started, in UTC.
    /// </summary>
    public DateTime? ActualStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when the work ended, in UTC.
    /// </summary>
    public DateTime? ActualEndUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets the approval policy of its CAB, the one its approval request follows.
    /// </summary>
    public string CabPolicyId { get; set; }

    /// <summary>
    /// Gets or sets its approval request.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets where its approval stands.
    /// </summary>
    public ChangeApprovalOutcome ApprovalOutcome { get; set; }

    /// <summary>
    /// Gets or sets how the review judged it.
    /// </summary>
    public ChangeReviewOutcome? ReviewOutcome { get; set; }

    /// <summary>
    /// Gets or sets what the review found.
    /// </summary>
    public string ReviewNotes { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket is a standard change template, which standard changes are made from and which
    /// never moves itself.
    /// </summary>
    public bool IsTemplate { get; set; }

    /// <summary>
    /// Gets or sets why it may be a template: the approval of its plan by someone who didn't write it. The site keeps it
    /// and drops it, with <see cref="IsTemplate"/>, when the plan changes.
    /// </summary>
    public ChangeTemplateApproval TemplateApproval { get; set; }

    /// <summary>
    /// Gets or sets the user ids of the people who wrote the plan since it was last approved, none of whom may approve it
    /// as a template. An empty id is an unknown writer. The site keeps it.
    /// </summary>
    public List<string> PlanWriterIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the template a standard change was made from.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the change calendar's event of the change.
    /// </summary>
    public string CalendarEventId { get; set; }
}

/// <summary>
/// The type of a change.
/// </summary>
public enum ChangeType
{
    /// <summary>
    /// A routine, low-risk change made from a template; pre-approved.
    /// </summary>
    Standard,

    /// <summary>
    /// A change its CAB approves before it is scheduled.
    /// </summary>
    Normal,

    /// <summary>
    /// A change that can't wait: implemented at once, approved after.
    /// </summary>
    Emergency,
}

/// <summary>
/// The risk of a change.
/// </summary>
public enum ChangeRisk
{
    /// <summary>
    /// Low.
    /// </summary>
    Low,

    /// <summary>
    /// Medium.
    /// </summary>
    Medium,

    /// <summary>
    /// High.
    /// </summary>
    High,

    /// <summary>
    /// Critical.
    /// </summary>
    Critical,
}

/// <summary>
/// Where a change is in its life.
/// </summary>
public enum ChangeState
{
    /// <summary>
    /// Being written.
    /// </summary>
    Draft,

    /// <summary>
    /// Submitted; its risk is assessed.
    /// </summary>
    Assessment,

    /// <summary>
    /// Waiting for its CAB.
    /// </summary>
    AwaitingApproval,

    /// <summary>
    /// Every CAB stage approved it.
    /// </summary>
    Approved,

    /// <summary>
    /// A CAB stage rejected it.
    /// </summary>
    Rejected,

    /// <summary>
    /// Approved and planned in a window.
    /// </summary>
    Scheduled,

    /// <summary>
    /// Being carried out.
    /// </summary>
    Implementing,

    /// <summary>
    /// Carried out.
    /// </summary>
    Implemented,

    /// <summary>
    /// Failed and undone.
    /// </summary>
    BackedOut,

    /// <summary>
    /// Being reviewed after it was carried out or backed out.
    /// </summary>
    Review,

    /// <summary>
    /// Finished.
    /// </summary>
    Closed,
}

/// <summary>
/// Where a change's approval stands.
/// </summary>
public enum ChangeApprovalOutcome
{
    /// <summary>
    /// No approval was asked.
    /// </summary>
    None,

    /// <summary>
    /// Waiting for the CAB.
    /// </summary>
    Pending,

    /// <summary>
    /// Approved.
    /// </summary>
    Approved,

    /// <summary>
    /// Rejected.
    /// </summary>
    Rejected,
}

/// <summary>
/// How a change's review judged it.
/// </summary>
public enum ChangeReviewOutcome
{
    /// <summary>
    /// It worked as planned.
    /// </summary>
    Successful,

    /// <summary>
    /// It worked, with issues.
    /// </summary>
    SuccessfulWithIssues,

    /// <summary>
    /// It failed.
    /// </summary>
    Failed,
}
