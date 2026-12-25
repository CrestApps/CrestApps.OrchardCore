using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Stamps projects and checks their rules: a name, at most <see cref="ProjectsConstants.MaxPhases"/> phases nested at
/// most <see cref="ProjectsConstants.MaxPhaseDepth"/> deep, budget lines on known phases, at most
/// <see cref="ProjectsConstants.MaxBaselines"/> baselines. The editor, recipes and the services go through it alike.
/// </summary>
internal sealed class ProjectHandler : AuditedCatalogEntryHandlerBase<Project>
{
    private readonly ProjectTaskStore _tasks;

    internal readonly IStringLocalizer S;

    public ProjectHandler(ProjectTaskStore tasks, IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ProjectHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _tasks = tasks;
        S = stringLocalizer;
    }

    public override async Task ValidatingAsync(ValidatingContext<Project> context, CancellationToken cancellationToken = default)
    {
        var project = context.Model;

        project.Name = project.Name?.Trim();
        project.Currency = string.IsNullOrWhiteSpace(project.Currency) ? null : project.Currency.Trim().ToUpperInvariant();
        project.Phases ??= [];
        project.BudgetLines ??= [];
        project.Baselines ??= [];
        project.Team ??= [];

        if (string.IsNullOrEmpty(project.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(Project.Name)]));
        }

        if (project.TargetEndDate is { } end && end < project.StartDate)
        {
            context.Result.Fail(new ValidationResult(S["The target end can't be before the start."], [nameof(Project.TargetEndDate)]));
        }

        foreach (var error in ProjectPhaseRules.Check(project.Phases, S))
        {
            context.Result.Fail(new ValidationResult(error, [nameof(Project.Phases)]));
        }

        var phaseIds = project.Phases.Select(phase => phase.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var line in project.BudgetLines)
        {
            line.Id ??= IdGenerator.GenerateId();

            if (!string.IsNullOrEmpty(line.PhaseId) && !phaseIds.Contains(line.PhaseId))
            {
                context.Result.Fail(new ValidationResult(S["A budget line names a phase the project doesn't have."], [nameof(Project.BudgetLines)]));
            }

            if (line.Hours < 0 || line.Amount < 0 && string.IsNullOrEmpty(line.ChangeOrderId))
            {
                context.Result.Fail(new ValidationResult(S["A budget line can't be negative unless a change order made it."], [nameof(Project.BudgetLines)]));
            }
        }

        if (project.Baselines.Count > ProjectsConstants.MaxBaselines)
        {
            context.Result.Fail(new ValidationResult(S["A project keeps at most {0} baselines.", ProjectsConstants.MaxBaselines], [nameof(Project.Baselines)]));
        }

        if (project.BudgetThresholdPercent is < 0 or > 1000)
        {
            context.Result.Fail(new ValidationResult(S["The budget alert is a share between 0 and 1000 percent."], [nameof(Project.BudgetThresholdPercent)]));
        }

        // A phase completes only when every task under it is completed or cancelled (plan M11 D rule 4).
        if (project.Phases.Any(phase => phase.Completed) && !string.IsNullOrEmpty(project.ItemId))
        {
            var tasks = await _tasks.ListByProjectAsync(project.ItemId, cancellationToken);

            foreach (var phase in project.Phases.Where(phase => phase.Completed))
            {
                var under = ProjectPhaseRules.Under(project.Phases, phase.Id);

                if (tasks.Any(task => task.PhaseId is not null && under.Contains(task.PhaseId) && task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled)))
                {
                    context.Result.Fail(new ValidationResult(S["The phase {0} can't be completed while it has tasks that are neither completed nor cancelled.", phase.Name], [nameof(Project.Phases)]));
                }
            }
        }
    }
}

/// <summary>
/// The rules of a list of phases, for projects and templates.
/// </summary>
internal static class ProjectPhaseRules
{
    // A phase and every phase nested under it.
    public static HashSet<string> Under(IEnumerable<ProjectPhase> phases, string phaseId)
    {
        var under = new HashSet<string>(StringComparer.Ordinal) { phaseId };
        var added = true;

        while (added)
        {
            added = false;

            foreach (var phase in phases)
            {
                if (phase.ParentPhaseId is not null && under.Contains(phase.ParentPhaseId) && under.Add(phase.Id))
                {
                    added = true;
                }
            }
        }

        return under;
    }

    public static IEnumerable<string> Check(IList<ProjectPhase> phases, IStringLocalizer S)
    {
        if (phases.Count > ProjectsConstants.MaxPhases)
        {
            yield return S["A project has at most {0} phases.", ProjectsConstants.MaxPhases];
        }

        foreach (var phase in phases)
        {
            phase.Id ??= IdGenerator.GenerateId();
            phase.Name = phase.Name?.Trim();
            phase.ParentPhaseId = string.IsNullOrWhiteSpace(phase.ParentPhaseId) ? null : phase.ParentPhaseId;

            if (string.IsNullOrEmpty(phase.Name))
            {
                yield return S["Every phase needs a name."];
            }
        }

        var byId = new Dictionary<string, ProjectPhase>(StringComparer.Ordinal);

        foreach (var phase in phases)
        {
            if (!byId.TryAdd(phase.Id, phase))
            {
                yield return S["Two phases have the same id {0}.", phase.Id];
            }
        }

        foreach (var phase in phases)
        {
            var depth = 1;
            var parentId = phase.ParentPhaseId;
            var seen = new HashSet<string>(StringComparer.Ordinal) { phase.Id };

            while (parentId is not null)
            {
                if (!byId.TryGetValue(parentId, out var parent))
                {
                    yield return S["The phase {0} sits in a phase the project doesn't have.", phase.Name];

                    break;
                }

                if (!seen.Add(parentId))
                {
                    yield return S["The phase {0} sits in itself.", phase.Name];

                    break;
                }

                depth++;
                parentId = parent.ParentPhaseId;
            }

            if (depth > ProjectsConstants.MaxPhaseDepth)
            {
                yield return S["Phases nest at most {0} deep.", ProjectsConstants.MaxPhaseDepth];
            }
        }
    }
}

/// <summary>
/// Stamps project tasks and checks them: a title, a project, a duration and effort not below zero, no dependency on
/// itself.
/// </summary>
internal sealed class ProjectTaskHandler : AuditedCatalogEntryHandlerBase<ProjectTask>
{
    internal readonly IStringLocalizer S;

    public ProjectTaskHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ProjectTaskHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ProjectTask> context, CancellationToken cancellationToken = default)
    {
        var task = context.Model;

        task.Title = task.Title?.Trim();
        task.Dependencies ??= [];
        task.SkillRequirements ??= [];

        if (string.IsNullOrEmpty(task.Title))
        {
            context.Result.Fail(new ValidationResult(S["Enter a title."], [nameof(ProjectTask.Title)]));
        }

        if (string.IsNullOrEmpty(task.ProjectId))
        {
            context.Result.Fail(new ValidationResult(S["A task belongs to a project."], [nameof(ProjectTask.ProjectId)]));
        }

        if (task.DurationMinutes < 0)
        {
            context.Result.Fail(new ValidationResult(S["The duration can't be negative."], [nameof(ProjectTask.DurationMinutes)]));
        }

        if (task.EstimateMinutes < 0 || task.RemainingMinutes < 0)
        {
            context.Result.Fail(new ValidationResult(S["The effort can't be negative."], [nameof(ProjectTask.EstimateMinutes)]));
        }

        if (task.Dependencies.Any(dependency => string.Equals(dependency.PredecessorTaskId, task.ItemId, StringComparison.Ordinal)))
        {
            context.Result.Fail(new ValidationResult(S["A task can't depend on itself."], [nameof(ProjectTask.Dependencies)]));
        }

        if (task.Dependencies.Any(dependency => !Enum.IsDefined(dependency.Type)))
        {
            context.Result.Fail(new ValidationResult(S["A dependency has an unknown type."], [nameof(ProjectTask.Dependencies)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps project types and checks they have a name.
/// </summary>
internal sealed class ProjectTypeHandler : AuditedCatalogEntryHandlerBase<ProjectType>
{
    internal readonly IStringLocalizer S;

    public ProjectTypeHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ProjectTypeHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ProjectType> context, CancellationToken cancellationToken = default)
    {
        context.Model.Name = context.Model.Name?.Trim();

        if (string.IsNullOrEmpty(context.Model.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(ProjectType.Name)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps project templates and checks them: a name, phases by the project rules, tasks with titles on known phases,
/// dependencies on the template's own tasks and no cycle.
/// </summary>
internal sealed class ProjectTemplateHandler : AuditedCatalogEntryHandlerBase<ProjectTemplate>
{
    internal readonly IStringLocalizer S;

    public ProjectTemplateHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ProjectTemplateHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
    {
        var template = context.Model;

        template.Name = template.Name?.Trim();
        template.Phases ??= [];
        template.Tasks ??= [];
        template.BudgetLines ??= [];

        if (string.IsNullOrEmpty(template.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(ProjectTemplate.Name)]));
        }

        foreach (var error in ProjectPhaseRules.Check(template.Phases, S))
        {
            context.Result.Fail(new ValidationResult(error, [nameof(ProjectTemplate.Phases)]));
        }

        var phaseIds = template.Phases.Select(phase => phase.Id).ToHashSet(StringComparer.Ordinal);
        var taskIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var task in template.Tasks)
        {
            task.Id ??= IdGenerator.GenerateId();
            task.Title = task.Title?.Trim();
            task.Dependencies ??= [];

            if (!taskIds.Add(task.Id))
            {
                context.Result.Fail(new ValidationResult(S["Two tasks have the same id {0}.", task.Id], [nameof(ProjectTemplate.Tasks)]));
            }

            if (string.IsNullOrEmpty(task.Title))
            {
                context.Result.Fail(new ValidationResult(S["Every task needs a title."], [nameof(ProjectTemplate.Tasks)]));
            }

            if (!string.IsNullOrEmpty(task.PhaseId) && !phaseIds.Contains(task.PhaseId))
            {
                context.Result.Fail(new ValidationResult(S["The task {0} names a phase the template doesn't have.", task.Title], [nameof(ProjectTemplate.Tasks)]));
            }

            if (task.DurationMinutes < 0 || task.EstimateMinutes < 0)
            {
                context.Result.Fail(new ValidationResult(S["The task {0} can't take negative time.", task.Title], [nameof(ProjectTemplate.Tasks)]));
            }
        }

        foreach (var task in template.Tasks)
        {
            if (task.Dependencies.Any(dependency => !taskIds.Contains(dependency.PredecessorTaskId ?? string.Empty)))
            {
                context.Result.Fail(new ValidationResult(S["The task {0} depends on a task the template doesn't have.", task.Title], [nameof(ProjectTemplate.Tasks)]));
            }
        }

        if (ProjectNetworks.HasCycle(template.Tasks.Select(task => (task.Id, (IEnumerable<string>)task.Dependencies.Select(dependency => dependency.PredecessorTaskId)))))
        {
            context.Result.Fail(new ValidationResult(S["The template's dependencies go round in a circle."], [nameof(ProjectTemplate.Tasks)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps change orders and checks them: a title and a project.
/// </summary>
internal sealed class ChangeOrderHandler : AuditedCatalogEntryHandlerBase<ChangeOrder>
{
    internal readonly IStringLocalizer S;

    public ChangeOrderHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ChangeOrderHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ChangeOrder> context, CancellationToken cancellationToken = default)
    {
        context.Model.Title = context.Model.Title?.Trim();

        if (string.IsNullOrEmpty(context.Model.Title))
        {
            context.Result.Fail(new ValidationResult(S["Enter a title."], [nameof(ChangeOrder.Title)]));
        }

        if (string.IsNullOrEmpty(context.Model.ProjectId))
        {
            context.Result.Fail(new ValidationResult(S["A change order belongs to a project."], [nameof(ChangeOrder.ProjectId)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Graph helpers of task networks.
/// </summary>
public static class ProjectNetworks
{
    /// <summary>
    /// Gets whether the links of a network go round in a circle (a link to a node the network doesn't have is ignored).
    /// </summary>
    /// <param name="nodes">Each node and the nodes it depends on.</param>
    /// <returns>Whether there is a cycle.</returns>
    public static bool HasCycle(IEnumerable<(string Id, IEnumerable<string> DependsOn)> nodes)
    {
        var edges = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var (id, dependsOn) in nodes)
        {
            if (id is not null)
            {
                edges[id] = [.. dependsOn.Where(other => other is not null)];
            }
        }

        var inDegree = edges.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        var successors = edges.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var (id, dependsOn) in edges)
        {
            foreach (var predecessor in dependsOn.Where(edges.ContainsKey))
            {
                inDegree[id]++;
                successors[predecessor].Add(id);
            }
        }

        var ready = new Queue<string>(inDegree.Where(pair => pair.Value == 0).Select(pair => pair.Key));
        var visited = 0;

        while (ready.TryDequeue(out var id))
        {
            visited++;

            foreach (var successor in successors[id])
            {
                if (--inDegree[successor] == 0)
                {
                    ready.Enqueue(successor);
                }
            }
        }

        return visited < edges.Count;
    }
}
