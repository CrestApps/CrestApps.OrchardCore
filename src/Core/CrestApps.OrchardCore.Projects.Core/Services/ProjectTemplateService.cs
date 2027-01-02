using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Makes projects from templates: the template's phases, tasks with their work roles (templates never name people),
/// dependencies and budget are copied under new ids, then the schedule is worked out once.
/// </summary>
public sealed class ProjectTemplateService : IProjectTemplateService
{
    private readonly ICatalog<ProjectTemplate> _templates;
    private readonly IProjectService _projects;
    private readonly ProjectDrafts _drafts;
    private readonly IProjectScheduleService _schedule;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplateService"/> class.
    /// </summary>
    public ProjectTemplateService(
        ICatalog<ProjectTemplate> templates,
        IProjectService projects,
        ProjectDrafts drafts,
        IProjectScheduleService schedule,
        ISession session,
        IStringLocalizer<ProjectTemplateService> stringLocalizer)
    {
        _templates = templates;
        _projects = projects;
        _drafts = drafts;
        _schedule = schedule;
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> CreateProjectAsync(string templateId, Project project, CancellationToken cancellationToken = default)
    {
        var result = await CreateUncommittedAsync(templateId, project, cancellationToken);

        if (!result.Succeeded)
        {
            return result;
        }

        await _session.SaveChangesAsync(cancellationToken);

        var outcome = await _schedule.RecalculateAsync(project.ItemId, cancellationToken);
        var saved = await _projects.FindAsync(project.ItemId, cancellationToken) ?? project;

        return ProjectResult<Project>.Success(saved, outcome.Succeeded ? [] : [outcome.Error]);
    }

    /// <summary>
    /// Copies a template into a new project and its tasks in the caller's unit of work, without committing it or
    /// working out the schedule, for callers that run inside another command's unit of work (such as a conversion).
    /// </summary>
    /// <param name="templateId">The template.</param>
    /// <param name="project">The new project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    public async Task<ProjectResult<Project>> CreateUncommittedAsync(string templateId, Project project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (string.IsNullOrEmpty(templateId) || await _templates.FindByIdAsync(templateId, cancellationToken) is not { } template)
        {
            return ProjectResult<Project>.Failure(S["The project template wasn't found."]);
        }

        var phaseIds = (template.Phases ?? []).ToDictionary(phase => phase.Id, _ => IdGenerator.GenerateId(), StringComparer.Ordinal);
        var taskIds = (template.Tasks ?? []).ToDictionary(task => task.Id, _ => IdGenerator.GenerateId(), StringComparer.Ordinal);

        project.TemplateId = template.ItemId;
        project.TypeId ??= template.TypeId;

        if (project.BillingMethod == default)
        {
            project.BillingMethod = template.BillingMethod;
        }

        project.Phases = [.. (template.Phases ?? []).Select(phase => new ProjectPhase
        {
            Id = phaseIds[phase.Id],
            Name = phase.Name,
            Order = phase.Order,
            ParentPhaseId = phase.ParentPhaseId is { } parent && phaseIds.TryGetValue(parent, out var parentId) ? parentId : null,
        })];

        // The template's budget, after the lines the project already has (such as an estimate's labor).
        project.BudgetLines = [.. project.BudgetLines ?? [], .. (template.BudgetLines ?? []).Select(line => new ProjectBudgetLine
        {
            Id = IdGenerator.GenerateId(),
            PhaseId = line.PhaseId is { } phase && phaseIds.TryGetValue(phase, out var phaseId) ? phaseId : null,
            Category = line.Category,
            Description = line.Description,
            Hours = line.Hours,
            Amount = line.Amount,
        })];

        var tasks = (template.Tasks ?? []).Select(source => new ProjectTask
        {
            ItemId = taskIds[source.Id],
            Title = source.Title,
            Description = source.Description,
            PhaseId = source.PhaseId is { } phase && phaseIds.TryGetValue(phase, out var phaseId) ? phaseId : null,
            WorkRoleId = source.WorkRoleId,
            DurationMinutes = source.DurationMinutes,
            EstimateMinutes = source.EstimateMinutes,
            RemainingMinutes = source.EstimateMinutes,
            BillingTrigger = source.BillingTrigger && source.DurationMinutes == 0,
            Dependencies = [.. (source.Dependencies ?? [])
                .Where(dependency => dependency.PredecessorTaskId is not null && taskIds.ContainsKey(dependency.PredecessorTaskId))
                .Select(dependency => new ProjectTaskDependency
                {
                    PredecessorTaskId = taskIds[dependency.PredecessorTaskId],
                    Type = dependency.Type,
                    LagMinutes = dependency.LagMinutes,
                })],
        }).ToList();

        return await _drafts.CreateAsync(project, tasks, cancellationToken);
    }
}
