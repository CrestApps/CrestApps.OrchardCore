using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// Shows a project template in the list (List and Grid layouts), and its editor in cards: General, Phases, Tasks and
/// Budget. Templates name work roles, never people.
/// </summary>
internal sealed class ProjectTemplateDisplayDriver : DisplayDriver<ProjectTemplate>
{
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<ProjectTemplateDisplayDriver>("General");
    private static readonly LocalizationSource _phasesSource = LocalizationSource.Create<ProjectTemplateDisplayDriver>("Phases");
    private static readonly LocalizationSource _tasksSource = LocalizationSource.Create<ProjectTemplateDisplayDriver>("Tasks");
    private static readonly LocalizationSource _budgetSource = LocalizationSource.Create<ProjectTemplateDisplayDriver>("Budget");

    private readonly ICatalog<ProjectType> _types;
    private readonly ICatalog<WorkRole> _workRoles;

    internal readonly IStringLocalizer S;

    public ProjectTemplateDisplayDriver(ICatalog<ProjectType> types, ICatalog<WorkRole> workRoles, IStringLocalizer<ProjectTemplateDisplayDriver> stringLocalizer)
    {
        _types = types;
        _workRoles = workRoles;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(ProjectTemplate template, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (template.Name ?? string.Empty).ToLowerInvariant();
        }

        return CombineAsync(
            View("ProjectTemplate_Fields_SummaryAdmin", template)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ProjectTemplate_Tags_SummaryAdmin", template)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ProjectTemplate_Buttons_SummaryAdmin", template).Location("Actions:5"),
            View("ProjectTemplate_ActionsMenu_SummaryAdmin", template).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(ProjectTemplate template, BuildEditorContext context)
        => Combine(
            Initialize<ProjectTemplateViewModel>("ProjectTemplateFields_Edit", async model =>
            {
                model.Name = template.Name;
                model.Description = template.Description;
                model.TypeId = template.TypeId;
                model.BillingMethod = template.BillingMethod;
                model.Active = template.Active;
                model.Types = [.. (await _types.GetAllAsync())
                    .Where(type => type.Active || type.ItemId == template.TypeId)
                    .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == template.TypeId))];
            }).Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<ProjectPhasesViewModel>("ProjectPhases_Edit", model =>
            {
                model.Phases = [.. (template.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new ProjectPhaseRow { Id = phase.Id, Name = phase.Name, ParentPhaseId = phase.ParentPhaseId, Order = phase.Order })];
            }).Location(l => l.Zone("Content", "2").Card(_phasesSource, "20")),
            Initialize<ProjectTemplateTasksViewModel>("ProjectTemplateTasks_Edit", async model =>
            {
                model.Phases = [.. (template.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new SelectListItem(phase.Name, phase.Id))];
                model.WorkRoles = [.. (await _workRoles.GetAllAsync()).Where(role => role.Active).OrderBy(role => role.Name, StringComparer.OrdinalIgnoreCase).Select(role => new SelectListItem(role.Name, role.ItemId))];
                model.Tasks = [.. (template.Tasks ?? []).Select(task => new ProjectTemplateTaskRow
                {
                    Id = task.Id,
                    Title = task.Title,
                    PhaseId = task.PhaseId,
                    WorkRoleId = task.WorkRoleId,
                    DurationHours = Math.Round(task.DurationMinutes / 60m, 2),
                    EstimateHours = Math.Round(task.EstimateMinutes / 60m, 2),
                    BillingTrigger = task.BillingTrigger,
                })];

                // Every predecessor of every task, one row each.
                model.Dependencies = [.. (template.Tasks ?? []).SelectMany(task => (task.Dependencies ?? []).Select(dependency => new ProjectTemplateDependencyRow
                {
                    TaskId = task.Id,
                    PredecessorId = dependency.PredecessorTaskId,
                    Type = dependency.Type,
                    LagHours = dependency.LagMinutes / 60m,
                }))];
            }).Location(l => l.Zone("Content", "3").Card(_tasksSource, "30")),
            Initialize<ProjectBudgetLinesViewModel>("ProjectBudgetLines_Edit", model =>
            {
                model.Phases = [.. (template.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new SelectListItem(phase.Name, phase.Id))];
                model.Lines = ProjectBudgetRows.From(template.BudgetLines);
            }).Location(l => l.Zone("Content", "4").Card(_budgetSource, "40")));

    public override async Task<IDisplayResult> UpdateAsync(ProjectTemplate template, UpdateEditorContext context)
    {
        var general = new ProjectTemplateViewModel();
        var phases = new ProjectPhasesViewModel();
        var tasks = new ProjectTemplateTasksViewModel();
        var budget = new ProjectBudgetLinesViewModel();

        await context.Updater.TryUpdateModelAsync(general, Prefix);
        await context.Updater.TryUpdateModelAsync(phases, Prefix);
        await context.Updater.TryUpdateModelAsync(tasks, Prefix);
        await context.Updater.TryUpdateModelAsync(budget, Prefix);

        template.Name = general.Name;
        template.Description = string.IsNullOrWhiteSpace(general.Description) ? null : general.Description.Trim();
        template.TypeId = string.IsNullOrEmpty(general.TypeId) ? null : general.TypeId;
        template.BillingMethod = general.BillingMethod;
        template.Active = general.Active;
        template.Phases = [.. (phases.Phases ?? [])
            .Where(row => !string.IsNullOrWhiteSpace(row.Name))
            .Select(row => new ProjectPhase
            {
                Id = string.IsNullOrEmpty(row.Id) ? IdGenerator.GenerateId() : row.Id,
                Name = row.Name.Trim(),
                ParentPhaseId = string.IsNullOrEmpty(row.ParentPhaseId) || row.ParentPhaseId == row.Id ? null : row.ParentPhaseId,
                Order = row.Order,
            })];

        var rows = (tasks.Tasks ?? []).Where(row => !string.IsNullOrWhiteSpace(row.Title)).ToList();

        foreach (var row in rows)
        {
            row.Id = string.IsNullOrEmpty(row.Id) ? IdGenerator.GenerateId() : row.Id;
        }

        // A task keeps every predecessor its rows name, once each; a row naming a task that is gone, or the task itself,
        // is left out.
        var ids = rows.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var dependencies = (tasks.Dependencies ?? [])
            .Where(row => !string.IsNullOrEmpty(row.TaskId) && !string.IsNullOrEmpty(row.PredecessorId) && row.TaskId != row.PredecessorId && ids.Contains(row.TaskId) && ids.Contains(row.PredecessorId))
            .GroupBy(row => row.TaskId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.DistinctBy(row => row.PredecessorId, StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        template.Tasks = [.. rows.Select(row => new ProjectTemplateTask
        {
            Id = row.Id,
            Title = row.Title.Trim(),
            PhaseId = string.IsNullOrEmpty(row.PhaseId) ? null : row.PhaseId,
            WorkRoleId = string.IsNullOrEmpty(row.WorkRoleId) ? null : row.WorkRoleId,
            DurationMinutes = Math.Max(0, (int)Math.Round(row.DurationHours * 60m)),
            EstimateMinutes = Math.Max(0, (int)Math.Round(row.EstimateHours * 60m)),
            BillingTrigger = row.BillingTrigger,
            Dependencies = [.. dependencies.GetValueOrDefault(row.Id, []).Select(dependency => new ProjectTaskDependency
            {
                PredecessorTaskId = dependency.PredecessorId,
                Type = dependency.Type,
                LagMinutes = (int)Math.Round(dependency.LagHours * 60m),
            })],
        })];
        template.BudgetLines = ProjectBudgetRows.To(budget.Lines);

        return Edit(template, context);
    }
}

/// <summary>
/// Reads and writes the budget rows of the editors.
/// </summary>
internal static class ProjectBudgetRows
{
    public static List<ProjectBudgetRow> From(IEnumerable<ProjectBudgetLine> lines)
        => [.. (lines ?? []).Select(line => new ProjectBudgetRow
        {
            Id = line.Id,
            PhaseId = line.PhaseId,
            Category = line.Category,
            Description = line.Description,
            Hours = line.Hours,
            Amount = line.Amount,
            ChangeOrderId = line.ChangeOrderId,
        })];

    public static List<ProjectBudgetLine> To(IEnumerable<ProjectBudgetRow> rows)
        => [.. (rows ?? [])
            .Where(row => row.Hours != 0 || row.Amount != 0 || !string.IsNullOrWhiteSpace(row.Description))
            .Select(row => new ProjectBudgetLine
            {
                Id = string.IsNullOrEmpty(row.Id) ? IdGenerator.GenerateId() : row.Id,
                PhaseId = string.IsNullOrEmpty(row.PhaseId) ? null : row.PhaseId,
                Category = row.Category,
                Description = string.IsNullOrWhiteSpace(row.Description) ? null : row.Description.Trim(),
                Hours = row.Hours,
                Amount = row.Amount,
                ChangeOrderId = string.IsNullOrEmpty(row.ChangeOrderId) ? null : row.ChangeOrderId,
            })];
}
