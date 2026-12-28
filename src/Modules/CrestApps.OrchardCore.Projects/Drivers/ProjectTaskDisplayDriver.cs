using CrestApps.Core.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Drivers;

/// <summary>
/// Shows a project task in the project's task list (List and Grid layouts), and its editor in cards: Task, Schedule,
/// Dependencies.
/// </summary>
internal sealed class ProjectTaskDisplayDriver : DisplayDriver<ProjectTask>
{
    private static readonly LocalizationSource _taskSource = LocalizationSource.Create<ProjectTaskDisplayDriver>("Task");

    private readonly ProjectStore _projects;
    private readonly ProjectTaskStore _tasks;
    private readonly ICatalog<WorkRole> _workRoles;
    private readonly ILocalClock _localClock;
    private readonly ProjectTimeAccess _timeAccess;
    private readonly IHttpContextAccessor _httpContextAccessor;

    // The project of the rows shown last: a task list is of one project, read once.
    private Project _project;

    internal readonly IStringLocalizer S;

    public ProjectTaskDisplayDriver(
        ProjectStore projects,
        ProjectTaskStore tasks,
        ICatalog<WorkRole> workRoles,
        ILocalClock localClock,
        ProjectTimeAccess timeAccess,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ProjectTaskDisplayDriver> stringLocalizer)
    {
        _projects = projects;
        _tasks = tasks;
        _workRoles = workRoles;
        _localClock = localClock;
        _timeAccess = timeAccess;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(ProjectTask task, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{task.Number} {task.Title}".ToLowerInvariant();
        }

        var canLogTime = false;

        if (!task.IsMilestone)
        {
            _project = _project?.ItemId == task.ProjectId ? _project : await _projects.FindByIdAsync(task.ProjectId);
            canLogTime = await _timeAccess.CanLogAsync(_httpContextAccessor.HttpContext?.User, _project, task);
        }

        return Combine(
            View("ProjectTask_Fields_SummaryAdmin", task)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ProjectTask_Status_SummaryAdmin", task)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("ProjectTask_Dates_SummaryAdmin", task)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:5"),
            View("ProjectTask_Buttons_SummaryAdmin", task).Location("Actions:5"),
            Initialize<ProjectTaskActionsViewModel>("ProjectTask_ActionsMenu_SummaryAdmin", model =>
            {
                model.Task = task;
                model.CanLogTime = canLogTime;
            }).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(ProjectTask task, BuildEditorContext context)
        => Initialize<ProjectTaskViewModel>("ProjectTaskFields_Edit", async model =>
        {
            var project = await _projects.FindByIdAsync(task.ProjectId);
            var others = (await _tasks.ListByProjectAsync(task.ProjectId)).Where(other => other.ItemId != task.ItemId).ToList();

            model.Number = task.Number;
            model.Title = task.Title;
            model.Description = task.Description;
            model.PhaseId = task.PhaseId;
            model.IsMilestone = task.IsMilestone && !string.IsNullOrEmpty(task.Title);
            model.DurationHours = Hours(task.DurationMinutes);
            model.EstimateHours = Hours(task.EstimateMinutes);
            model.RemainingHours = Hours(task.RemainingMinutes);
            model.AssigneeUserId = task.AssigneeUserId;
            model.WorkRoleId = task.WorkRoleId;
            model.BillingTrigger = task.BillingTrigger;
            model.PinnedStart = task.PinnedStartUtc is { } pinned ? (await _localClock.ConvertToLocalAsync(pinned)).DateTime : null;
            model.Phases = [.. (project?.Phases ?? []).OrderBy(phase => phase.Order).Select(phase => new SelectListItem(phase.Name, phase.Id, phase.Id == task.PhaseId))];
            model.WorkRoles = [.. (await _workRoles.GetAllAsync())
                .Where(role => role.Active || role.ItemId == task.WorkRoleId)
                .OrderBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
                .Select(role => new SelectListItem(role.Name, role.ItemId, role.ItemId == task.WorkRoleId))];
            model.Tasks = [.. others.Select(other => new SelectListItem($"{other.Number} {other.Title}", other.ItemId))];
            model.Dependencies = [.. (task.Dependencies ?? []).Select(dependency => new ProjectDependencyRow
            {
                PredecessorTaskId = dependency.PredecessorTaskId,
                Type = dependency.Type,
                LagHours = Hours(dependency.LagMinutes),
            })];
        }).Location(l => l.Zone("Content", "1").Card(_taskSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(ProjectTask task, UpdateEditorContext context)
    {
        var model = new ProjectTaskViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        task.Title = model.Title;
        task.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        task.PhaseId = string.IsNullOrEmpty(model.PhaseId) ? null : model.PhaseId;
        task.DurationMinutes = model.IsMilestone ? 0 : Minutes(model.DurationHours);
        task.EstimateMinutes = model.IsMilestone ? 0 : Minutes(model.EstimateHours);
        task.RemainingMinutes = model.IsMilestone ? 0 : Minutes(model.RemainingHours);
        task.AssigneeUserId = string.IsNullOrEmpty(model.AssigneeUserId) ? null : model.AssigneeUserId;
        task.WorkRoleId = string.IsNullOrEmpty(model.WorkRoleId) ? null : model.WorkRoleId;
        task.BillingTrigger = model.IsMilestone && model.BillingTrigger;
        task.PinnedStartUtc = model.PinnedStart is { } pinned ? await _localClock.ToUtcLenientAsync(pinned) : null;
        task.Dependencies = [.. (model.Dependencies ?? [])
            .Where(row => !string.IsNullOrEmpty(row.PredecessorTaskId))
            .Select(row => new ProjectTaskDependency
            {
                PredecessorTaskId = row.PredecessorTaskId,
                Type = row.Type,
                LagMinutes = (int)Math.Round(row.LagHours * 60m, MidpointRounding.AwayFromZero),
            })];

        if (!model.IsMilestone && task.DurationMinutes == 0)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(ProjectTaskViewModel.DurationHours), S["A task that isn't a milestone takes some time. Enter its duration."]);
        }

        return Edit(task, context);
    }

    private static decimal Hours(int minutes)
        => Math.Round(minutes / 60m, 2, MidpointRounding.AwayFromZero);

    private static int Minutes(decimal hours)
        => Math.Max(0, (int)Math.Round(hours * 60m, MidpointRounding.AwayFromZero));
}
