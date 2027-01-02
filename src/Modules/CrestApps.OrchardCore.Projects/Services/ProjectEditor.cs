using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Starts, edits and saves projects for their admin pages.
/// </summary>
public sealed class ProjectEditor
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly IProjectService _projects;
    private readonly IProjectScheduleService _schedule;
    private readonly ICatalogManager<Project> _manager;
    private readonly ICatalog<ProjectTemplate> _templates;
    private readonly IProjectTemplateService _templateService;
    private readonly IDisplayManager<Project> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly ILocalClock _localClock;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;

    public ProjectEditor(
        IProjectService projects,
        IProjectScheduleService schedule,
        ICatalogManager<Project> manager,
        ICatalog<ProjectTemplate> templates,
        IProjectTemplateService templateService,
        IDisplayManager<Project> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        ILocalClock localClock,
        IDistributedLock locks,
        ISession session)
    {
        _projects = projects;
        _schedule = schedule;
        _manager = manager;
        _templates = templates;
        _templateService = templateService;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _localClock = localClock;
        _locks = locks;
        _session = session;
    }

    /// <summary>
    /// The templates a project can be made from, by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<IReadOnlyList<ProjectTemplate>> ListTemplatesAsync(CancellationToken cancellationToken = default)
        => [.. (await _templates.GetAllAsync(cancellationToken)).Where(template => template.Active).OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Starts a project the user manages, from today. It isn't saved.
    /// </summary>
    /// <param name="user">Who starts it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<Project> NewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var project = await _manager.NewAsync(cancellationToken: cancellationToken);

        project.ManagerUserId ??= user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (project.StartDate == default)
        {
            project.StartDate = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        }

        return project;
    }

    /// <summary>
    /// Starts the project with its template's type and billing; its phases, tasks and budget are copied on save.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="templateId">The template, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The template, or <see langword="null"/> when there is none.</returns>
    public async Task<ProjectTemplate> ApplyTemplateAsync(Project project, string templateId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(templateId) || await _templates.FindByIdAsync(templateId, cancellationToken) is not { } template)
        {
            return null;
        }

        project.TypeId ??= template.TypeId;
        project.BillingMethod = template.BillingMethod;

        return template;
    }

    /// <summary>
    /// Builds the editor of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="isNew">Whether it's being added.</param>
    public async Task<IShape> BuildAsync(Project project, bool isNew)
        => await _displayManager.BuildEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew);

    /// <summary>
    /// Reads the posted editor into a project and checks its rules, so their errors show on their fields.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="isNew">Whether it's being added.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<IShape> UpdateAsync(Project project, bool isNew, CancellationToken cancellationToken = default)
    {
        var editor = await _displayManager.UpdateEditorAsync(project, _updateModelAccessor.ModelUpdater, isNew);

        await CatalogEntryValidation.ValidateAsync(_manager, project, _updateModelAccessor.ModelUpdater, nameof(Project), cancellationToken);

        return editor;
    }

    /// <summary>
    /// Adds a project, with what its template copies to it.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="template">The template, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public Task<ProjectResult<Project>> CreateAsync(Project project, ProjectTemplate template, CancellationToken cancellationToken = default)
        => template is null
            ? _projects.CreateAsync(project, cancellationToken)
            : _templateService.CreateProjectAsync(template.ItemId, project, cancellationToken);

    /// <summary>
    /// Applies the posted editor to a project and saves it, then works out its schedule again.
    /// </summary>
    /// <param name="id">The project.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<ProjectSaveResult> SaveAsync(string id, CancellationToken cancellationToken = default)
    {
        Project project = null;
        IShape editor = null;
        var saved = false;

        // The form is applied to the project as it is stored now, under its lock, and committed before the lock is
        // released: a change order approved while the form was open keeps its budget line, and a recalculation or
        // another command can't write an older copy over this save.
        var locked = await _session.ChangeLockedAsync(_locks, [ProjectsConstants.LockPrefix + id], _lockTimeout, _lockExpiration, async work =>
        {
            project = await work.ReadFreshAsync(() => _manager.FindByIdAsync(id, cancellationToken).AsTask(), ProjectsConstants.CollectionName);

            if (project is null)
            {
                return false;
            }

            editor = await UpdateAsync(project, isNew: false, cancellationToken);

            if (_updateModelAccessor.ModelUpdater.ModelState.IsValid)
            {
                await _manager.UpdateAsync(project, null, cancellationToken);
                saved = true;
            }

            return true;
        }, cancellationToken);

        return new ProjectSaveResult
        {
            Locked = locked.Locked,
            Project = project,
            Editor = editor,
            Schedule = locked.Locked && saved ? await _schedule.RecalculateAsync(id, cancellationToken) : null,
        };
    }
}
