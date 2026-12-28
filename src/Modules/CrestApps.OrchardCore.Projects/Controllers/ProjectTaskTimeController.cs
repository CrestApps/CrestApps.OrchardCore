using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// Logs time on a project task through Time Tracker: the entry's source is the task, so it is charged to the project's
/// agreement, approved by the project's manager and counted in the project's actuals. Only a person of the project logs
/// time on it (<see cref="ProjectTimeAccess"/>), in one of the stages people choose for themselves, and never on a closed
/// or cancelled project. The page is there only when Time Tracker is on.
/// </summary>
[Admin]
public sealed class ProjectTaskTimeController : Controller
{
    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTaskTimeController"/> class.
    /// </summary>
    public ProjectTaskTimeController(
        IProjectService projects,
        IProjectTaskService tasks,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<ProjectTaskTimeController> htmlLocalizer)
    {
        _projects = projects;
        _tasks = tasks;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the form to log time on a task.
    /// </summary>
    /// <param name="id">The task.</param>
    [Admin("projects/tasks/{id}/time", "ProjectTaskTime")]
    public async Task<IActionResult> LogTime(string id)
    {
        if (HttpContext.RequestServices.GetService<ITimeStageManager>() is not { } stages)
        {
            return NotFound();
        }

        if (await LoggableAsync(id) is not { } found)
        {
            return Forbid();
        }

        var start = DefaultStart((await _localClock.GetLocalNowAsync()).DateTime);

        return View(new ProjectTaskTimeViewModel
        {
            Task = found.Task,
            Project = found.Project,
            Date = DateOnly.FromDateTime(start),
            StartTime = TimeOnly.FromDateTime(start),
            Hours = DefaultHours,
            Stages = await StagesAsync(stages, null),
        });
    }

    /// <summary>
    /// Logs time on a task.
    /// </summary>
    /// <param name="id">The task.</param>
    /// <param name="model">The time.</param>
    [HttpPost]
    [ActionName(nameof(LogTime))]
    [Admin("projects/tasks/{id}/time", "ProjectTaskTime")]
    public async Task<IActionResult> LogTimePost(string id, ProjectTaskTimeViewModel model)
    {
        if (HttpContext.RequestServices.GetService<ITimeTrackerService>() is not { } time
            || HttpContext.RequestServices.GetService<ITimeStageManager>() is not { } stages)
        {
            return NotFound();
        }

        if (await LoggableAsync(id) is not { } found)
        {
            return Forbid();
        }

        if (model.Hours is <= 0 or > 24)
        {
            ModelState.AddModelError(nameof(model.Hours), H["Enter between 0 and 24 hours."].Value);
        }

        // Only the stages the form offers: one kept for managers or another clock can't be posted.
        if (string.IsNullOrEmpty(model.StageId) || await stages.FindByIdAsync(model.StageId, HttpContext.RequestAborted) is not { Enabled: true, SelfService: true })
        {
            ModelState.AddModelError(nameof(model.StageId), H["Choose one of your stages."].Value);
        }

        if (ModelState.IsValid)
        {
            var startUtc = await _localClock.ToUtcLenientAsync(model.Date.ToDateTime(model.StartTime));
            var result = await time.AddAsync(new TimeEntry
            {
                UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
                UserName = User.Identity?.Name,
                StageId = model.StageId,
                StartUtc = startUtc,
                EndUtc = startUtc.AddMinutes((double)Math.Round(model.Hours * 60m)),
                Source = ProjectsConstants.TimeSource,
                SourceRef = ProjectTime.SourceRefOf(found.Task.ItemId),
                WorkRoleId = found.Task.WorkRoleId,
                Note = string.IsNullOrWhiteSpace(model.Note) ? $"{found.Task.Number} {found.Task.Title}" : model.Note.Trim(),
            }, User.Identity?.Name, null, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The time has been logged on {0}.", found.Task.Number]);

                return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = found.Project.ItemId, tab = "tasks" });
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        model.Task = found.Task;
        model.Project = found.Project;
        model.Stages = await StagesAsync(stages, model.StageId);

        return View(model);
    }

    private async Task<(ProjectTask Task, Project Project)?> LoggableAsync(string taskId)
    {
        if (await _tasks.FindAsync(taskId, HttpContext.RequestAborted) is not { } task
            || await _projects.FindAsync(task.ProjectId, HttpContext.RequestAborted) is not { } project
            || !await HttpContext.RequestServices.GetRequiredService<ProjectTimeAccess>().CanLogAsync(User, project, task, HttpContext.RequestAborted))
        {
            return null;
        }

        return (task, project);
    }

    private const int DefaultHours = 1;

    /// <summary>
    /// The start the page offers: 9:00 today once that hour has passed, otherwise the last whole hour before now, rounded
    /// down to the quarter hour, so the offered time is never in the future (time can't be recorded ahead).
    /// </summary>
    /// <param name="now">The user's local time now.</param>
    internal static DateTime DefaultStart(DateTime now)
    {
        var nine = now.Date.AddHours(9);

        if (nine.AddHours(DefaultHours) <= now)
        {
            return nine;
        }

        var start = now.AddHours(-DefaultHours);

        return new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute / 15 * 15, 0, start.Kind);
    }

    private static async Task<IList<SelectListItem>> StagesAsync(ITimeStageManager stages, string selected)
        => [.. (await stages.GetAllAsync())
            .Where(stage => stage.Enabled && stage.SelfService)
            .OrderBy(stage => stage.Position)
            .Select(stage => new SelectListItem(stage.Name, stage.ItemId, stage.ItemId == selected))];
}
