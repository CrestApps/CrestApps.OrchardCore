using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A project: fixed-scope work for an account (or the company itself), planned in phases and tasks on a working
/// calendar, with a budget, baselines and change orders. Phases, budget lines and baselines are few and edited with the
/// project, so they live inside its document (decision D-08); tasks are many and edited at the same time by different
/// people, so each is its own record (<see cref="ProjectTask"/>).
/// </summary>
public sealed class Project : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the number, such as PRJ-00042, given when the project is created.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the project delivers.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the project type (<see cref="ProjectType"/>), or <see langword="null"/>.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets the account the project is for, or <see langword="null"/> for an internal project.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets where the project stands.
    /// </summary>
    public ProjectStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the project manager's view of how it is going.
    /// </summary>
    public ProjectHealth Health { get; set; }

    /// <summary>
    /// Gets or sets why the health is what it is.
    /// </summary>
    public string HealthComment { get; set; }

    /// <summary>
    /// Gets or sets the day the work starts, in the project calendar's time zone. The schedule starts at its first
    /// working minute.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets the day the work should be done by, or <see langword="null"/>.
    /// </summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>
    /// Gets or sets the Business Hours schedule the project works by: its weekly hours, holidays and time zone. Without
    /// one, the project works Monday to Friday, 09:00 to 17:00 in the site's time zone.
    /// </summary>
    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets the user who manages the project.
    /// </summary>
    public string ManagerUserId { get; set; }

    /// <summary>
    /// Gets or sets the people on the project and the work roles they fill.
    /// </summary>
    public List<ProjectMember> Team { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement the project's work is charged to, or <see langword="null"/>.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the estimate the project was made from, or <see langword="null"/>.
    /// </summary>
    public string EstimateId { get; set; }

    /// <summary>
    /// Gets or sets the section of the estimate the project was made from, when it was made from one.
    /// </summary>
    public string EstimateSectionId { get; set; }

    /// <summary>
    /// Gets or sets the template the project was made from, or <see langword="null"/>.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the currency of the budget, as an ISO 4217 code.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the project is billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the phases, at most <see cref="ProjectsConstants.MaxPhases"/>.
    /// </summary>
    public List<ProjectPhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the budget, by phase and category.
    /// </summary>
    public List<ProjectBudgetLine> BudgetLines { get; set; } = [];

    /// <summary>
    /// Gets or sets the share of the budget, in percent, at which the project's observers are told; 0 turns it off.
    /// </summary>
    public int BudgetThresholdPercent { get; set; } = ProjectsConstants.DefaultBudgetThresholdPercent;

    /// <summary>
    /// Gets or sets the thresholds already reached, in percent, so each is told once.
    /// </summary>
    public List<int> ThresholdsReached { get; set; } = [];

    /// <summary>
    /// Gets or sets the baselines captured, at most <see cref="ProjectsConstants.MaxBaselines"/>, oldest first.
    /// </summary>
    public List<ProjectBaseline> Baselines { get; set; } = [];

    /// <summary>
    /// Gets or sets the first working minute of the schedule, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? ScheduledStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the schedule, in UTC, from the last recalculation.
    /// </summary>
    public DateTime? ScheduledFinishUtc { get; set; }

    /// <summary>
    /// Gets or sets when the schedule was last worked out, in UTC.
    /// </summary>
    public DateTime? ScheduledUtc { get; set; }

    /// <summary>
    /// Gets or sets why the project was closed although something kept it from closing.
    /// </summary>
    public string CloseOverrideReason { get; set; }

    /// <summary>
    /// Gets or sets the blockers the close override passed over.
    /// </summary>
    public List<string> OverriddenBlockers { get; set; } = [];

    /// <summary>
    /// Gets or sets when the project was closed, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
