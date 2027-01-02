using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A project as the projects API and the <c>project.*</c> webhooks give it: its ids, values, phases and schedule. The
/// budget is in it only for callers who may see the project's money, and never in a webhook.
/// </summary>
public sealed class ProjectApiModel
{
    public string Id { get; init; }

    public string Number { get; init; }

    public string Name { get; init; }

    public string Description { get; init; }

    public string TypeId { get; init; }

    public string AccountId { get; init; }

    /// <summary>
    /// Gets the status: Planning, Active, OnHold, Completed, Closed or Cancelled.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// Gets the health: Green, Amber or Red.
    /// </summary>
    public string Health { get; init; }

    public string HealthComment { get; init; }

    /// <summary>
    /// Gets the day the work starts, as yyyy-MM-dd.
    /// </summary>
    public string StartDate { get; init; }

    /// <summary>
    /// Gets the day the work should be done by, as yyyy-MM-dd, or <see langword="null"/>.
    /// </summary>
    public string TargetEndDate { get; init; }

    public string HoursScheduleId { get; init; }

    public string ManagerUserId { get; init; }

    public IReadOnlyList<ProjectApiMember> Team { get; init; } = [];

    public string AgreementId { get; init; }

    public string EstimateId { get; init; }

    public string TemplateId { get; init; }

    public string Currency { get; init; }

    /// <summary>
    /// Gets how the project is billed: TimeAndMaterials, FixedPrice, Retainer or NonBillable.
    /// </summary>
    public string BillingMethod { get; init; }

    public IReadOnlyList<ProjectApiPhase> Phases { get; init; } = [];

    public DateTime? ScheduledStartUtc { get; init; }

    public DateTime? ScheduledFinishUtc { get; init; }

    public DateTime? ClosedUtc { get; init; }

    /// <summary>
    /// Gets why the project was closed although something kept it from closing.
    /// </summary>
    public string CloseOverrideReason { get; init; }

    public DateTime CreatedUtc { get; init; }

    public DateTime? ModifiedUtc { get; init; }

    /// <summary>
    /// Gets the budget, for callers who may see the project's money; otherwise <see langword="null"/>.
    /// </summary>
    public ProjectApiBudget Budget { get; init; }

    /// <summary>
    /// Builds the model of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="includeBudget">Whether the budget is in it: only for callers who may see the project's money.</param>
    /// <returns>The model.</returns>
    public static ProjectApiModel From(Project project, bool includeBudget = false)
    {
        ArgumentNullException.ThrowIfNull(project);

        return new ProjectApiModel
        {
            Id = project.ItemId,
            Number = project.Number,
            Name = project.Name,
            Description = project.Description,
            TypeId = project.TypeId,
            AccountId = project.AccountId,
            Status = project.Status.ToString(),
            Health = project.Health.ToString(),
            HealthComment = project.HealthComment,
            StartDate = ProjectApiDates.Format(project.StartDate),
            TargetEndDate = project.TargetEndDate is { } end ? ProjectApiDates.Format(end) : null,
            HoursScheduleId = project.HoursScheduleId,
            ManagerUserId = project.ManagerUserId,
            Team = [.. (project.Team ?? []).Select(member => new ProjectApiMember { UserId = member.UserId, WorkRoleId = member.WorkRoleId })],
            AgreementId = project.AgreementId,
            EstimateId = project.EstimateId,
            TemplateId = project.TemplateId,
            Currency = project.Currency,
            BillingMethod = project.BillingMethod.ToString(),
            Phases = [.. (project.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new ProjectApiPhase
            {
                Id = phase.Id,
                Name = phase.Name,
                Order = phase.Order,
                ParentPhaseId = phase.ParentPhaseId,
                Completed = phase.Completed,
                StartUtc = phase.StartUtc,
                FinishUtc = phase.FinishUtc,
                EffortMinutes = phase.EffortMinutes,
            })],
            ScheduledStartUtc = project.ScheduledStartUtc,
            ScheduledFinishUtc = project.ScheduledFinishUtc,
            ClosedUtc = project.ClosedUtc,
            CloseOverrideReason = project.CloseOverrideReason,
            CreatedUtc = project.CreatedUtc,
            ModifiedUtc = project.ModifiedUtc,
            Budget = includeBudget ? ProjectApiBudget.From(project) : null,
        };
    }
}
