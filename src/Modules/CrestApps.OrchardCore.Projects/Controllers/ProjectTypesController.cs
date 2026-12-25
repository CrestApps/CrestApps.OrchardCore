using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The project types page under Projects.
/// </summary>
[Admin]
public sealed class ProjectTypesController : CatalogAdminController<ProjectType>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTypesController"/> class.
    /// </summary>
    public ProjectTypesController(
        ICatalogManager<ProjectType> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ProjectType> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ProjectTypesController> htmlLocalizer,
        IStringLocalizer<ProjectTypesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ProjectsPermissions.ManageProjectTemplates;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Project type"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New project type"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The project type has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The project type has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The project type has been removed."];

    /// <inheritdoc/>
    protected override string GetName(ProjectType entry)
        => entry?.Name;

    /// <summary>
    /// Lists the project types.
    /// </summary>
    [Admin("project-types", "ProjectTypesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new project type.
    /// </summary>
    [Admin("project-types/create", "ProjectTypesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new project type.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("project-types/create", "ProjectTypesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a project type.
    /// </summary>
    /// <param name="id">The type's id.</param>
    [Admin("project-types/edit/{id}", "ProjectTypesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a project type.
    /// </summary>
    /// <param name="id">The type's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("project-types/edit/{id}", "ProjectTypesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a project type.
    /// </summary>
    /// <param name="id">The type's id.</param>
    [HttpPost]
    [Admin("project-types/delete/{id}", "ProjectTypesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
