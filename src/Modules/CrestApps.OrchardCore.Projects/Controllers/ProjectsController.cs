using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The Projects work area: the list of the projects the viewer may see, a project's page with its tabs, its editor,
/// and its status, schedule and close commands. Every action checks the viewer's project scope.
/// </summary>
[Admin]
public sealed class ProjectsController : Controller
{
    private const int PageSize = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly IProjectService _projects;
    private readonly IProjectTaskService _tasks;
    private readonly IProjectScheduleService _schedule;
    private readonly IProjectBudgetService _budgets;
    private readonly IChangeOrderService _changeOrders;
    private readonly IProjectAccessService _access;
    private readonly ICatalogManager<Project> _manager;
    private readonly ICatalog<ProjectType> _types;
    private readonly ICatalog<ProjectTemplate> _templates;
    private readonly IProjectTemplateService _templateService;
    private readonly IDisplayManager<Project> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentManager _contentManager;
    private readonly UserManager<IUser> _userManager;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;
    private readonly ILocalClock _localClock;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly PagerOptions _pagerOptions;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsController"/> class.
    /// </summary>
    public ProjectsController(
        IProjectService projects,
        IProjectTaskService tasks,
        IProjectScheduleService schedule,
        IProjectBudgetService budgets,
        IChangeOrderService changeOrders,
        IProjectAccessService access,
        ICatalogManager<Project> manager,
        ICatalog<ProjectType> types,
        ICatalog<ProjectTemplate> templates,
        IProjectTemplateService templateService,
        IDisplayManager<Project> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        UserManager<IUser> userManager,
        INotifier notifier,
        IShapeFactory shapeFactory,
        ILocalClock localClock,
        IDistributedLock locks,
        ISession session,
        IOptions<PagerOptions> pagerOptions,
        IHtmlLocalizer<ProjectsController> htmlLocalizer,
        IStringLocalizer<ProjectsController> stringLocalizer)
    {
        _projects = projects;
        _tasks = tasks;
        _schedule = schedule;
        _budgets = budgets;
        _changeOrders = changeOrders;
        _access = access;
        _manager = manager;
        _types = types;
        _templates = templates;
        _templateService = templateService;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _authorizationService = authorizationService;
        _contentManager = contentManager;
        _userManager = userManager;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        _localClock = localClock;
        _locks = locks;
        _session = session;
        _pagerOptions = pagerOptions.Value;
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

        var pager = new Pager(pagerParameters, _pagerOptions);
        var (projects, count) = await _projects.ListAsync(scope, new ProjectListQuery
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

        var pagerShape = await _shapeFactory.PagerAsync(pager, count, routeData);

        options.CanCreate = await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ManageProjects);
        options.Templates = options.CanCreate
            ? [.. (await _templates.GetAllAsync(HttpContext.RequestAborted)).Where(template => template.Active).OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)]
            : [];
        options.List = new AdminListContext<Project>
        {
            Source = projects,
            ToolbarActions = await _shapeFactory.CreateAdminListFiltersAsync(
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

        var project = await NewProjectAsync();

        await FromTemplateAsync(project, templateId);

        return View(new EditCatalogEntryViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew: true),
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

        var project = await NewProjectAsync();
        var template = await FromTemplateAsync(project, templateId);
        var editor = await _displayManager.UpdateEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew: true);

        // The project's rules are checked here, on what the editor bound, so they show on their fields.
        var rulesPassed = await CatalogEntryValidation.ValidateAsync(_manager, project, _updateModelAccessor.ModelUpdater, nameof(Project), HttpContext.RequestAborted);

        if (rulesPassed && ModelState.IsValid)
        {
            var result = template is null
                ? await _projects.CreateAsync(project, HttpContext.RequestAborted)
                : await _templateService.CreateProjectAsync(template.ItemId, project, HttpContext.RequestAborted);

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

        var tasks = await _tasks.ListAsync(project.ItemId, HttpContext.RequestAborted);
        var model = new ProjectPageViewModel
        {
            Project = project,
            Tab = string.IsNullOrEmpty(tab) ? "overview" : tab.ToLowerInvariant(),
            Tasks = tasks,
            TaskList = new AdminListContext<ProjectTask> { Source = tasks },
            CanEdit = await _access.CanEditAsync(User, project, HttpContext.RequestAborted),
            CanViewFinancials = await _access.CanViewFinancialsAsync(User, project, HttpContext.RequestAborted),
            NextStatuses = ProjectLifecycleNames.Next(project.Status),
            UserNames = await UserNamesAsync([project.ManagerUserId, .. (project.Team ?? []).Select(member => member.UserId), .. tasks.Select(task => task.AssigneeUserId)]),
        };

        if (!string.IsNullOrEmpty(project.AccountId) && await _contentManager.GetAsync(project.AccountId, VersionOptions.Latest) is { } account)
        {
            model.AccountName = account.DisplayText;
        }

        if (!string.IsNullOrEmpty(project.TypeId) && await _types.FindByIdAsync(project.TypeId, HttpContext.RequestAborted) is { } type)
        {
            model.TypeName = type.Name;
        }

        if (project.Status == ProjectStatus.Completed)
        {
            model.CloseBlockers = await _projects.GetCloseBlockersAsync(project.ItemId, HttpContext.RequestAborted);
        }

        if (model.Tab == "budget" && model.CanViewFinancials)
        {
            model.Budget = await _budgets.GetSummaryAsync(project, HttpContext.RequestAborted);
        }

        // Whether the user may approve change orders doesn't depend on the tab asked for in the query string.
        model.CanApproveChangeOrders = await _authorizationService.AuthorizeAsync(User, ProjectsPermissions.ApproveChangeOrders);

        if (model.Tab == "changes")
        {
            model.ChangeOrderList = new AdminListContext<ChangeOrder> { Source = await _changeOrders.ListAsync(project.ItemId, HttpContext.RequestAborted) };
        }

        return View(model);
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
            Editor = await _displayManager.BuildEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew: false),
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

        Project project = null;
        IShape editor = null;
        var saved = false;

        // The form is applied to the project as it is stored now, under its lock, and committed before the lock is
        // released: a change order approved while the form was open keeps its budget line, and a recalculation or
        // another command can't write an older copy over this save.
        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + id], _lockTimeout, _lockExpiration, async work =>
        {
            project = await work.ReadFreshAsync(() => _manager.FindByIdAsync(id, HttpContext.RequestAborted).AsTask(), ProjectsConstants.CollectionName);

            if (project is null)
            {
                return false;
            }

            editor = await _displayManager.UpdateEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew: false);

            // The project's rules are checked here, on what the editor bound, so they show on their fields.
            var rulesPassed = await CatalogEntryValidation.ValidateAsync(_manager, project, _updateModelAccessor.ModelUpdater, nameof(Project), HttpContext.RequestAborted);

            if (rulesPassed && ModelState.IsValid)
            {
                await _manager.UpdateAsync(project, null, HttpContext.RequestAborted);
                saved = true;
            }

            return true;
        }, HttpContext.RequestAborted);

        if (!locked.Locked)
        {
            await _notifier.ErrorAsync(H["The project is being changed by someone else. Try again."]);

            return RedirectToAction(nameof(Edit), new { id });
        }

        if (project is null)
        {
            return NotFound();
        }

        if (saved)
        {
            var outcome = await _schedule.RecalculateAsync(project.ItemId, HttpContext.RequestAborted);

            await _notifier.SuccessAsync(H["The project has been updated."]);

            if (!outcome.Succeeded)
            {
                await _notifier.WarningAsync(await ScheduleErrorAsync(outcome));
            }

            return RedirectToAction(nameof(Display), new { id });
        }

        return View(new EditCatalogEntryViewModel { DisplayName = project.Name, Editor = editor });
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

    private async Task<Project> NewProjectAsync()
    {
        var project = await _manager.NewAsync(cancellationToken: HttpContext.RequestAborted);

        project.ManagerUserId ??= User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (project.StartDate == default)
        {
            project.StartDate = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        }

        return project;
    }

    // A project made from a template starts with its type and billing; its phases, tasks and budget are copied on save.
    private async Task<ProjectTemplate> FromTemplateAsync(Project project, string templateId)
    {
        if (string.IsNullOrEmpty(templateId) || await _templates.FindByIdAsync(templateId, HttpContext.RequestAborted) is not { } template)
        {
            return null;
        }

        project.TypeId ??= template.TypeId;
        project.BillingMethod = template.BillingMethod;
        ViewData["Template"] = template;

        return template;
    }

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

    private async Task<IReadOnlyDictionary<string, string>> UserNamesAsync(IEnumerable<string> userIds)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var userId in userIds.Where(userId => !string.IsNullOrEmpty(userId)).Distinct(StringComparer.Ordinal))
        {
            if (await _userManager.FindByIdAsync(userId) is { } user)
            {
                names[userId] = user.UserName;
            }
        }

        return names;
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
