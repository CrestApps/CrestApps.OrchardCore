using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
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
    private readonly ICatalogManager<ProjectTask> _tasks;
    private readonly IProjectScheduleService _schedule;
    private readonly INumberSeries _numbers;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplateService"/> class.
    /// </summary>
    public ProjectTemplateService(
        ICatalog<ProjectTemplate> templates,
        IProjectService projects,
        ICatalogManager<ProjectTask> tasks,
        IProjectScheduleService schedule,
        INumberSeries numbers,
        ISession session,
        IStringLocalizer<ProjectTemplateService> stringLocalizer)
    {
        _templates = templates;
        _projects = projects;
        _tasks = tasks;
        _schedule = schedule;
        _numbers = numbers;
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<ProjectResult<Project>> CreateProjectAsync(string templateId, Project project, CancellationToken cancellationToken = default)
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
        project.BudgetLines = [.. (template.BudgetLines ?? []).Select(line => new ProjectBudgetLine
        {
            Id = IdGenerator.GenerateId(),
            PhaseId = line.PhaseId is { } phase && phaseIds.TryGetValue(phase, out var phaseId) ? phaseId : null,
            Category = line.Category,
            Description = line.Description,
            Hours = line.Hours,
            Amount = line.Amount,
        })];

        var created = await _projects.CreateAsync(project, cancellationToken);

        if (!created.Succeeded)
        {
            return created;
        }

        var order = 0;

        foreach (var source in template.Tasks ?? [])
        {
            var task = await _tasks.NewAsync(cancellationToken: cancellationToken);

            task.ItemId = taskIds[source.Id];
            task.ProjectId = project.ItemId;
            task.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Task, null, cancellationToken)).Text;
            task.Order = ++order;
            task.Title = source.Title;
            task.Description = source.Description;
            task.PhaseId = source.PhaseId is { } phase && phaseIds.TryGetValue(phase, out var phaseId) ? phaseId : null;
            task.WorkRoleId = source.WorkRoleId;
            task.DurationMinutes = source.DurationMinutes;
            task.EstimateMinutes = source.EstimateMinutes;
            task.RemainingMinutes = source.EstimateMinutes;
            task.BillingTrigger = source.BillingTrigger && source.DurationMinutes == 0;
            task.Dependencies = [.. (source.Dependencies ?? [])
                .Where(dependency => dependency.PredecessorTaskId is not null && taskIds.ContainsKey(dependency.PredecessorTaskId))
                .Select(dependency => new ProjectTaskDependency
                {
                    PredecessorTaskId = taskIds[dependency.PredecessorTaskId],
                    Type = dependency.Type,
                    LagMinutes = dependency.LagMinutes,
                })];

            var validation = await _tasks.ValidateAsync(task, cancellationToken);

            if (!validation.Succeeded)
            {
                return ProjectResult<Project>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
            }

            await _tasks.CreateAsync(task, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        var outcome = await _schedule.RecalculateAsync(project.ItemId, cancellationToken);
        var saved = await _projects.FindAsync(project.ItemId, cancellationToken) ?? project;

        return ProjectResult<Project>.Success(saved, outcome.Succeeded ? [] : [outcome.Error]);
    }
}
