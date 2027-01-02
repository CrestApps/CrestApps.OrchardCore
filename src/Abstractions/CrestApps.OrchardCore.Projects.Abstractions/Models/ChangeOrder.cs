using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A change of a project's scope, effort and budget, approved before it changes the budget.
/// Draft → Submitted → Approved or Rejected; Approved → Applied. Submitted → Draft when its approval request is withdrawn.
/// </summary>
public sealed class ChangeOrder : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the project.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the number, such as CO-00042.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what changes and why.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the phase the change is for, or <see langword="null"/>.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the budget category the change adds to.
    /// </summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the effort the change adds, in minutes; negative removes effort.
    /// </summary>
    public int EffortDeltaMinutes { get; set; }

    /// <summary>
    /// Gets or sets the amount the change adds to the budget, in the project's currency; negative removes.
    /// </summary>
    public decimal AmountDelta { get; set; }

    /// <summary>
    /// Gets or sets where the change order stands.
    /// </summary>
    public ChangeOrderStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the approval request that decides it, or <see langword="null"/>.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets when it was submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who submitted it, or <see langword="null"/> while it is a draft or when a workflow
    /// did. The person never decides it.
    /// </summary>
    public string SubmittedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who last changed its effort or its amount, or <see langword="null"/> when nobody
    /// signed in did. The person never decides it.
    /// </summary>
    public string FiguresChangedByUserId { get; set; }

    /// <summary>
    /// Gets or sets when it was approved or rejected, in UTC.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets who approved or rejected it.
    /// </summary>
    public string DecidedBy { get; set; }

    /// <summary>
    /// Gets or sets the decider's note.
    /// </summary>
    public string DecisionNote { get; set; }

    /// <summary>
    /// Gets or sets when its budget line was added to the project, in UTC.
    /// </summary>
    public DateTime? AppliedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
