using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The tasks of a project: add, change, delete, move on their life cycle and achieve milestones. Each action checks that
/// the viewer may change the task's project.
/// </summary>
[Admin]
public sealed class ProjectTasksController : Controller
{
    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly IProjectAccessService _access;
    private readonly ICatalogManager<ProjectTask> _manager;
    private readonly IDisplayManager<ProjectTask> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTasksController"/> class.
    /// </summary>
    public ProjectTasksController(
        IProjectService projects,
        IProjectTaskService tasks,
        IProjectAccessService access,
        ICatalogManager<ProjectTask> manager,
        IDisplayManager<ProjectTask> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ProjectTasksController> htmlLocalizer)
    {
        _projects = projects;
        _tasks = tasks;
        _access = access;
        _manager = manager;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the editor of a new task of a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="milestone">Whether the new task is a milestone.</param>
    [Admin("projects/detail/{projectId}/tasks/create", "ProjectTasksCreate")]
    public async Task<IActionResult> Create(string projectId, bool milestone = false)
    {
        if (await EditableProjectAsync(projectId) is not { } project)
        {
            return Forbid();
        }

        var task = await NewTaskAsync(project, milestone);

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(task, _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    /// <summary>
    /// Saves a new task.
    /// </summary>
    /// <param name="projectId">The project.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("projects/detail/{projectId}/tasks/create", "ProjectTasksCreate")]
    public async Task<IActionResult> CreatePost(string projectId)
    {
        if (await EditableProjectAsync(projectId) is not { } project)
        {
            return Forbid();
        }

        var task = await NewTaskAsync(project, milestone: false);
        var editor = await _displayManager.UpdateEditorAsync(task, _updateModelAccessor.ModelUpdater, isNew: true);

        if (ModelState.IsValid)
        {
            var result = await _tasks.CreateAsync(task, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await NotifyAsync(result, H["The task {0} has been added.", result.Value.Number]);

                return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = projectId, tab = "tasks" });
            }

            AddErrors(result.Errors);
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel { Editor = editor });
    }

    /// <summary>
    /// Shows the editor of a task.
    /// </summary>
    /// <param name="id">The task.</param>
    [Admin("projects/tasks/{id}/edit", "ProjectTasksEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (await _tasks.FindAsync(id, HttpContext.RequestAborted) is not { } task || await EditableProjectAsync(task.ProjectId) is not { } project)
        {
            return Forbid();
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = task.Title,
            Editor = await _displayManager.BuildEditorAsync(task, _updateModelAccessor.ModelUpdater, isNew: false),
        });
    }

    /// <summary>
    /// Saves a task.
    /// </summary>
    /// <param name="id">The task.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("projects/tasks/{id}/edit", "ProjectTasksEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        if (await _tasks.FindAsync(id, HttpContext.RequestAborted) is not { } task || await EditableProjectAsync(task.ProjectId) is not { } project)
        {
            return Forbid();
        }

        var editor = await _displayManager.UpdateEditorAsync(task, _updateModelAccessor.ModelUpdater, isNew: false);

        if (ModelState.IsValid)
        {
            var result = await _tasks.UpdateAsync(task, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await NotifyAsync(result, H["The task has been updated."]);

                return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = task.ProjectId, tab = "tasks" });
            }

            AddErrors(result.Errors);
        }

        ViewData["Project"] = project;

        return View(new EditCatalogEntryViewModel { DisplayName = task.Title, Editor = editor });
    }

    /// <summary>
    /// Moves a task to a status.
    /// </summary>
    /// <param name="id">The task.</param>
    /// <param name="status">The status.</param>
    [HttpPost]
    [Admin("projects/tasks/{id}/status", "ProjectTasksStatus")]
    public async Task<IActionResult> SetStatus(string id, ProjectTaskStatus status)
    {
        if (await _tasks.FindAsync(id, HttpContext.RequestAborted) is not { } task || await VisibleProjectAsync(task.ProjectId) is not { } project)
        {
            return Forbid();
        }

        // The assignee moves their own task; changing anyone else's takes the right to change the project.
        if (!IsAssignee(task) && !await _access.CanEditAsync(User, project, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        var result = await _tasks.SetStatusAsync(id, status, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The task's status has been changed."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = task.ProjectId, tab = "tasks" });
    }

    /// <summary>
    /// Marks a milestone achieved.
    /// </summary>
    /// <param name="id">The milestone.</param>
    [HttpPost]
    [Admin("projects/tasks/{id}/achieve", "ProjectTasksAchieve")]
    public async Task<IActionResult> Achieve(string id)
    {
        if (await _tasks.FindAsync(id, HttpContext.RequestAborted) is not { } task || await EditableProjectAsync(task.ProjectId) is null)
        {
            return Forbid();
        }

        var result = await _tasks.AchieveMilestoneAsync(id, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The milestone has been achieved."]);

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = task.ProjectId, tab = "tasks" });
    }

    /// <summary>
    /// Deletes a task.
    /// </summary>
    /// <param name="id">The task.</param>
    [HttpPost]
    [Admin("projects/tasks/{id}/delete", "ProjectTasksDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (await _tasks.FindAsync(id, HttpContext.RequestAborted) is not { } task || await EditableProjectAsync(task.ProjectId) is null)
        {
            return Forbid();
        }

        var errors = await _tasks.DeleteAsync(id, HttpContext.RequestAborted);

        if (errors.Count == 0)
        {
            await _notifier.SuccessAsync(H["The task has been deleted."]);
        }
        else
        {
            foreach (var error in errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return RedirectToAction(nameof(ProjectsController.Display), "Projects", new { id = task.ProjectId, tab = "tasks" });
    }

    private bool IsAssignee(ProjectTask task)
        => !string.IsNullOrEmpty(task.AssigneeUserId)
            && string.Equals(task.AssigneeUserId, User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, StringComparison.Ordinal);

    private async Task<ProjectTask> NewTaskAsync(Project project, bool milestone)
    {
        var task = await _manager.NewAsync(cancellationToken: HttpContext.RequestAborted);

        task.ProjectId = project.ItemId;
        task.DurationMinutes = milestone ? 0 : 480;
        task.EstimateMinutes = milestone ? 0 : 480;

        return task;
    }

    private async Task<Project> EditableProjectAsync(string projectId)
        => await _projects.FindAsync(projectId, HttpContext.RequestAborted) is { } project && await _access.CanEditAsync(User, project, HttpContext.RequestAborted)
            ? project
            : null;

    private async Task<Project> VisibleProjectAsync(string projectId)
        => await _projects.FindAsync(projectId, HttpContext.RequestAborted) is { } project && await _access.CanViewAsync(User, project, HttpContext.RequestAborted)
            ? project
            : null;

    private async Task NotifyAsync(ProjectResult<ProjectTask> result, LocalizedHtmlString success)
    {
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }

            return;
        }

        await _notifier.SuccessAsync(success);

        foreach (var warning in result.Warnings)
        {
            await _notifier.WarningAsync(H["{0}", warning]);
        }
    }

    private void AddErrors(IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }
}
