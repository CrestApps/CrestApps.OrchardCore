using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Rates.Controllers;

/// <summary>
/// The work roles page under Content &gt; Rates.
/// </summary>
[Admin]
public sealed class WorkRolesController : CatalogAdminController<WorkRole>
{
    private readonly IWorkRoleManager _workRoles;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRolesController"/> class.
    /// </summary>
    public WorkRolesController(
        IWorkRoleManager manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<WorkRole> displayManager,
        INotifier notifier,
        IHtmlLocalizer<WorkRolesController> htmlLocalizer,
        IStringLocalizer<WorkRolesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
        _workRoles = manager;
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => RatesPermissions.ManageRates;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Work role"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New work role"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The work role has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The work role has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The work role has been removed."];

    /// <inheritdoc/>
    protected override string GetName(WorkRole entry)
        => string.IsNullOrWhiteSpace(entry?.Name) ? entry?.Code : entry.Name;

    // A role cards or people use is kept: the message says what uses it.
    /// <inheritdoc/>
    protected override async Task<bool> CanDeleteAsync(WorkRole model)
    {
        if (await _workRoles.GetUsagesAsync(model, HttpContext.RequestAborted) is { Count: > 0 } uses)
        {
            await Notifier.ErrorAsync(H["It is in use and can't be removed: {0}. Turn it off instead.", string.Join(", ", uses)]);

            return false;
        }

        return true;
    }

    /// <summary>
    /// Lists the work roles.
    /// </summary>
    [Admin("rates/work-roles", "WorkRolesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new work role.
    /// </summary>
    [Admin("rates/work-roles/create", "WorkRolesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new work role.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("rates/work-roles/create", "WorkRolesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a work role.
    /// </summary>
    /// <param name="id">The role's id.</param>
    [Admin("rates/work-roles/edit/{id}", "WorkRolesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a work role.
    /// </summary>
    /// <param name="id">The role's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("rates/work-roles/edit/{id}", "WorkRolesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a work role nothing uses.
    /// </summary>
    /// <param name="id">The role's id.</param>
    [HttpPost]
    [Admin("rates/work-roles/delete/{id}", "WorkRolesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
