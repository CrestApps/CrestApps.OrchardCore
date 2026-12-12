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
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Projects.Controllers;

/// <summary>
/// The project templates page under Projects.
/// </summary>
[Admin]
[Feature(ProjectsConstants.Features.Templates)]
public sealed class ProjectTemplatesController : CatalogAdminController<ProjectTemplate>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplatesController"/> class.
    /// </summary>
    public ProjectTemplatesController(
        ICatalogManager<ProjectTemplate> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<ProjectTemplate> displayManager,
        INotifier notifier,
        IHtmlLocalizer<ProjectTemplatesController> htmlLocalizer,
        IStringLocalizer<ProjectTemplatesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ProjectsPermissions.ManageProjectTemplates;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Project template"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New project template"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The project template has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The project template has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The project template has been removed."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString ClonedNotification
        => H["The project template has been copied."];

    /// <inheritdoc/>
    protected override string GetName(ProjectTemplate entry)
        => entry?.Name;

    /// <inheritdoc/>
    protected override void SetName(ProjectTemplate entry, string name)
        => entry.Name = name;

    /// <summary>
    /// Lists the project templates.
    /// </summary>
    [Admin("project-templates", "ProjectTemplatesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new project template.
    /// </summary>
    [Admin("project-templates/create", "ProjectTemplatesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new project template.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("project-templates/create", "ProjectTemplatesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a project template.
    /// </summary>
    /// <param name="id">The template's id.</param>
    [Admin("project-templates/edit/{id}", "ProjectTemplatesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a project template.
    /// </summary>
    /// <param name="id">The template's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("project-templates/edit/{id}", "ProjectTemplatesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Copies a project template.
    /// </summary>
    /// <param name="id">The template's id.</param>
    [HttpPost]
    [Admin("project-templates/clone/{id}", "ProjectTemplatesClone")]
    public Task<IActionResult> Clone(string id)
        => ClonePostAsync(id);

    /// <summary>
    /// Deletes a project template.
    /// </summary>
    /// <param name="id">The template's id.</param>
    [HttpPost]
    [Admin("project-templates/delete/{id}", "ProjectTemplatesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
