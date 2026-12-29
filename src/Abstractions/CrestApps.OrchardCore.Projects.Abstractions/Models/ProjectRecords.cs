using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A kind of project, such as Customer onboarding or Migration, with the template its new projects start from.
/// </summary>
public sealed class ProjectType : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what projects of the type are for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the template new projects of the type start from, or <see langword="null"/>.
    /// </summary>
    public string DefaultTemplateId { get; set; }

    /// <summary>
    /// Gets or sets how new projects of the type are billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets whether the type can be chosen for new projects.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// A plan new projects are made from: phases, tasks with the work roles they need (never people, plan M11 D rule 7),
/// their dependencies and the budget.
/// </summary>
public sealed class ProjectTemplate : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what projects made from the template deliver.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the project type of the projects made from it, or <see langword="null"/>.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets how projects made from it are billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the phases.
    /// </summary>
    public List<ProjectPhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the tasks.
    /// </summary>
    public List<ProjectTemplateTask> Tasks { get; set; } = [];

    /// <summary>
    /// Gets or sets the budget.
    /// </summary>
    public List<ProjectBudgetLine> BudgetLines { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the template can be chosen for new projects.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// A task of a template.
/// </summary>
public sealed class ProjectTemplateTask
{
    /// <summary>
    /// Gets or sets the id, unique within the template; dependencies name it.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the phase, by its id in the template.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what the task is about.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the work role the task needs.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets how long it takes on the calendar, in working minutes; 0 makes it a milestone.
    /// </summary>
    public int DurationMinutes { get; set; }

    /// <summary>
    /// Gets or sets the effort it is estimated to take, in minutes.
    /// </summary>
    public int EstimateMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the milestone triggers billing once achieved.
    /// </summary>
    public bool BillingTrigger { get; set; }

    /// <summary>
    /// Gets or sets the template tasks it depends on; <see cref="ProjectTaskDependency.PredecessorTaskId"/> holds the
    /// template task's id.
    /// </summary>
    public List<ProjectTaskDependency> Dependencies { get; set; } = [];
}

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

/// <summary>
/// Where a change order stands.
/// </summary>
public enum ChangeOrderStatus
{
    /// <summary>Being written.</summary>
    Draft,

    /// <summary>Waiting for approval.</summary>
    Submitted,

    /// <summary>Approved; its budget line is added next.</summary>
    Approved,

    /// <summary>Rejected.</summary>
    Rejected,

    /// <summary>Its budget line is on the project.</summary>
    Applied,
}
