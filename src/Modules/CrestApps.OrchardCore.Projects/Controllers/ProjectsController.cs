using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.AdminLists;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The Projects work area: the list of the projects the viewer may see, a project's page with its tabs, its editor,
/// and its status, schedule and close commands. Every action checks the viewer's project scope.
/// </summary>
[Admin]
public sealed class ProjectsController : Controller
{
    private const int PageSize = 50;

    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly IProjectScheduleService _schedule;
    private readonly ProjectEditor _projectEditor;
    private readonly ProjectPageBuilder _page;
    private readonly IProjectAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly AdminListShapes _lists;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsController"/> class.
    /// </summary>
    public ProjectsController(
        IProjectService projects,
        IProjectTaskService tasks,
        IProjectScheduleService schedule,
        ProjectEditor projectEditor,
        ProjectPageBuilder page,
        IProjectAccessService access,
        IAuthorizationService authorizationService,
        INotifier notifier,
        AdminListShapes lists,
        IHtmlLocalizer<ProjectsController> htmlLocalizer,
        IStringLocalizer<ProjectsController> stringLocalizer)
    {
        _projects = projects;
        _tasks = tasks;
        _schedule = schedule;
        _projectEditor = projectEditor;
        _page = page;
        _access = access;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _lists = lists;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the projects the viewer may see.
    /// </summary>
    /// <param name="options">The filter.</param>
    /// <param name="pagerParameters">The page.</param>
    [Admin("projects", "ProjectsIndex")]
    public async Task<IActionResult> Index(ProjectListViewModel options, PagerParameters pagerParameters)
    {
        if (await _access.GetScopeAsync(User, HttpContext.RequestAborted) is not { } scope)
        {
            return Forbid();
        }

        options ??= new ProjectListViewModel();

        var pager = _lists.CreatePager(pagerParameters);
        var (projects, count) = await _projects.PageAsync(scope, new ProjectListQuery
        {
            Search = options.Search,
            Status = options.Status,
            ManagerUserId = options.Mine ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null,
            Skip = pager.GetStartIndex(),
            Take = pager.PageSize,
        }, HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd("Search", options.Search);
        }

        if (options.Status is { } status)
        {
            routeData.Values.TryAdd("Status", status.ToString());
        }

        if (options.Mine)
        {
            routeData.Values.TryAdd("Mine", "true");
        }

        var pagerShape = await _lists.PagerAsync(pager, count, routeData);

        options.CanCreate = await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ManageProjects);
        options.Templates = options.CanCreate
            ? await _projectEditor.ListTemplatesAsync(HttpContext.RequestAborted)
            : [];
        options.List = new AdminListContext<Project>
        {
            Source = projects,
            ToolbarActions = await _lists.FiltersAsync(
                "Projects",
                "projects-filter",
                new AdminListFilter(nameof(options.Status),
                [
                    new SelectListItem(S["Any status"], string.Empty, options.Status is null),
                    StatusItem(ProjectStatus.Planning, S["Planning"]),
                    StatusItem(ProjectStatus.Active, S["Active"]),
                    StatusItem(ProjectStatus.OnHold, S["On hold"]),
                    StatusItem(ProjectStatus.Completed, S["Completed"]),
                    StatusItem(ProjectStatus.Closed, S["Closed"]),
                    StatusItem(ProjectStatus.Cancelled, S["Cancelled"]),
                ], S["Status"], S["Status"]),
                new AdminListFilter(nameof(options.Mine),
                [
                    new SelectListItem(S["All I can see"], "false", !options.Mine),
                    new SelectListItem(S["I manage"], "true", options.Mine),
                ], S["Show"], S["Show"])),
            Pager = pagerShape,
        };

        return View(options);

        SelectListItem StatusItem(ProjectStatus value, string text)
            => new(text, value.ToString(), options.Status == value);
    }

    /// <summary>
    /// Shows the editor of a new project.
    /// </summary>
    /// <param name="templateId">The template the project is made from, or <see langword="null"/>.</param>
    [Admin("projects/create", "ProjectsCreate")]
    public async Task<IActionResult> Create(string templateId = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ManageProjects))
        {
            return Forbid();
        }

        var project = await _projectEditor.NewAsync(User, HttpContext.RequestAborted);

        ViewData["Template"] = await _projectEditor.ApplyTemplateAsync(project, templateId, HttpContext.RequestAborted);

        return View(new EditCatalogEntryViewModel
        {
            Editor = await _projectEditor.BuildAsync(project, isNew: true),
        });
    }

    /// <summary>
    /// Saves a new project.
    /// </summary>
    /// <param name="templateId">The template the project is made from, or <see langword="null"/>.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("projects/create", "ProjectsCreate")]
    public async Task<IActionResult> CreatePost(string templateId = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ManageProjects))
        {
            return Forbid();
        }

        var project = await _projectEditor.NewAsync(User, HttpContext.RequestAborted);
        var template = await _projectEditor.ApplyTemplateAsync(project, templateId, HttpContext.RequestAborted);

        ViewData["Template"] = template;

        var editor = await _projectEditor.UpdateAsync(project, isNew: true, HttpContext.RequestAborted);

        if (ModelState.IsValid)
        {
            var result = await _projectEditor.CreateAsync(project, template, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The project {0} has been added.", result.Value.Number]);

                return RedirectToAction(nameof(Display), new { id = result.Value.ItemId });
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        return View(new EditCatalogEntryViewModel { Editor = editor });
    }

    /// <summary>
    /// Shows a project's page.
    /// </summary>
    /// <param name="id">The project.</param>
    /// <param name="tab">The tab: overview (the default) or tasks.</param>
    [Admin("projects/detail/{id}", "ProjectsDisplay")]
    public async Task<IActionResult> Display(string id, string tab = null)
    {
        if (await _projects.FindAsync(id, HttpContext.RequestAborted) is not { } project)
        {
            return NotFound();
        }

        if (!await _access.CanViewAsync(User, project, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        return View(await _page.BuildAsync(project, tab, User, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Shows the editor of a project.
    /// </summary>
    /// <param name="id">The project.</param>
    [Admin("projects/detail/{id}/edit", "ProjectsEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (await EditableAsync(id) is not { } project)
        {
            return Forbid();
        }

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = project.Name,
            Editor = await _projectEditor.BuildAsync(project, isNew: false),
        });
    }

    /// <summary>
    /// Saves a project.
    /// </summary>
    /// <param name="id">The project.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("projects/detail/{id}/edit", "ProjectsEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        if (await EditableAsync(id) is null)
        {
            return Forbid();
        }

        var save = await _projectEditor.SaveAsync(id, HttpContext.RequestAborted);

        if (!save.Locked)
        {
            await _notifier.ErrorAsync(H["The project is being changed by someone else. Try again."]);

            return RedirectToAction(nameof(Edit), new { id });
        }

        if (save.Project is null)
        {
            return NotFound();
        }

        if (save.Schedule is { } outcome)
        {
            await _notifier.SuccessAsync(H["The project has been updated."]);

            if (!outcome.Succeeded)
            {
                await _notifier.WarningAsync(await ScheduleErrorAsync(outcome));
            }

            return RedirectToAction(nameof(Display), new { id });
        }

        return View(new EditCatalogEntryViewModel { DisplayName = save.Project.Name, Editor = save.Editor });
    }

    /// <summary>
    /// Moves a project to another status.
    /// </summary>
    /// <param name="id">The project.</param>
    /// <param name="status">The status.</param>
    [HttpPost]
    [Admin("projects/detail/{id}/status", "ProjectsStatus")]
    public async Task<IActionResult> ChangeStatus(string id, ProjectStatus status)
    {
        if (await EditableAsync(id) is null)
        {
            return Forbid();
        }

        var result = await _projects.ChangeStatusAsync(id, status, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result.Errors, H["The project's status has been changed."]);

        return RedirectToAction(nameof(Display), new { id });
    }

    /// <summary>
    /// Closes a completed project, with a reason when something keeps it from closing.
    /// </summary>
    /// <param name="id">The project.</param>
    /// <param name="overrideReason">Why it closes despite its blockers.</param>
    [HttpPost]
    [Admin("projects/detail/{id}/close", "ProjectsClose")]
    public async Task<IActionResult> Close(string id, string overrideReason)
    {
        if (await EditableAsync(id) is null)
        {
            return Forbid();
        }

        var result = await _projects.CloseAsync(id, overrideReason, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result.Errors, H["The project has been closed."]);

        return RedirectToAction(nameof(Display), new { id });
    }

    /// <summary>
    /// Works out a project's schedule again.
    /// </summary>
    /// <param name="id">The project.</param>
    [HttpPost]
    [Admin("projects/detail/{id}/recalculate", "ProjectsRecalculate")]
    public async Task<IActionResult> Recalculate(string id)
    {
        if (await EditableAsync(id) is null)
        {
            return Forbid();
        }

        var outcome = await _schedule.RecalculateAsync(id, HttpContext.RequestAborted);

        if (!outcome.Succeeded)
        {
            await _notifier.ErrorAsync(await ScheduleErrorAsync(outcome));
        }
        else
        {
            await _notifier.SuccessAsync(H["The schedule has been worked out again: {0} tasks changed.", outcome.ChangedTasks]);
        }

        return RedirectToAction(nameof(Display), new { id, tab = "tasks" });
    }

    /// <summary>
    /// Captures a baseline of a project's schedule, effort and budget.
    /// </summary>
    /// <param name="id">The project.</param>
    /// <param name="name">The baseline's name, or empty to number it.</param>
    [HttpPost]
    [Admin("projects/detail/{id}/baseline", "ProjectsBaseline")]
    public async Task<IActionResult> CaptureBaseline(string id, string name)
    {
        if (await EditableAsync(id) is null)
        {
            return Forbid();
        }

        var result = await _projects.CaptureBaselineAsync(id, name, User.Identity?.Name, HttpContext.RequestAborted);

        await NotifyAsync(result.Errors, H["The baseline has been captured."]);

        return RedirectToAction(nameof(Display), new { id, tab = "baselines" });
    }

    /// <summary>
    /// Deletes a project that is still planned or was cancelled, with its tasks.
    /// </summary>
    /// <param name="id">The project.</param>
    [HttpPost]
    [Admin("projects/detail/{id}/delete", "ProjectsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (await EditableAsync(id) is not { } project || !await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ManageProjects))
        {
            return Forbid();
        }

        if (project.Status is not (ProjectStatus.Planning or ProjectStatus.Cancelled))
        {
            await _notifier.ErrorAsync(H["Only a project still in planning, or cancelled, can be deleted."]);

            return RedirectToAction(nameof(Display), new { id });
        }

        // The project goes with its tasks and change orders; a cancelled project's tasks can't be deleted one by one.
        var errors = await _projects.DeleteAsync(id, HttpContext.RequestAborted);

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }

            return RedirectToAction(nameof(Display), new { id });
        }

        await _notifier.SuccessAsync(H["The project has been deleted."]);

        return RedirectToAction(nameof(Index));
    }

    // Why the schedule couldn't be worked out, in words, naming the task when there is one.
    private async Task<LocalizedHtmlString> ScheduleErrorAsync(ProjectScheduleOutcome outcome)
    {
        var task = string.IsNullOrEmpty(outcome.ErrorTaskId) ? null : (await _tasks.FindAsync(outcome.ErrorTaskId, HttpContext.RequestAborted))?.Title ?? outcome.ErrorTaskId;

        return outcome.Error switch
        {
            ProjectsConstants.ScheduleErrors.Cycle => H["The schedule can't be worked out: the dependencies go round in a circle at the task {0}.", task],
            ProjectsConstants.ScheduleErrors.PinBeforeProjectStart => H["The schedule can't be worked out: the task {0} is pinned before the project starts. Move its pin or the project's start.", task],
            "locked" => H["The schedule wasn't worked out again because the project is being changed by someone else. Try again."],
            _ => H["The schedule can't be worked out: {0}.", outcome.Error],
        };
    }

    private async Task<Project> EditableAsync(string id)
        => await _projects.FindAsync(id, HttpContext.RequestAborted) is { } project && await _access.CanEditAsync(User, project, HttpContext.RequestAborted)
            ? project
            : null;

    private async Task NotifyAsync(IReadOnlyList<string> errors, LocalizedHtmlString success)
    {
        if (errors.Count == 0)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        foreach (var error in errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }
    }
}

/// <summary>
/// The statuses a project page offers to move to: closing has its own form.
/// </summary>
internal static class ProjectLifecycleNames
{
    public static IReadOnlyList<ProjectStatus> Next(ProjectStatus from)
        => [.. CrestApps.OrchardCore.Projects.Core.Services.ProjectLifecycle.Next(from).Where(status => status != ProjectStatus.Closed)];
}
