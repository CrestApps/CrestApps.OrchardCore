using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ResourcePlanning.Controllers;

/// <summary>
/// The capacity profiles page under Workforce.
/// </summary>
[Admin]
public sealed class CapacityProfilesController : CatalogAdminController<CapacityProfile>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CapacityProfilesController"/> class.
    /// </summary>
    public CapacityProfilesController(
        ICatalogManager<CapacityProfile> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<CapacityProfile> displayManager,
        INotifier notifier,
        IHtmlLocalizer<CapacityProfilesController> htmlLocalizer,
        IStringLocalizer<CapacityProfilesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => ResourcePlanningPermissions.ManageCapacityProfiles;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Capacity profile"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New capacity profile"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The capacity profile has been added."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The capacity profile has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The capacity profile has been removed."];

    /// <inheritdoc/>
    protected override string GetName(CapacityProfile entry)
        => S["Capacity profile"];

    /// <inheritdoc/>
    protected override IEnumerable<CapacityProfile> OrderAll(IEnumerable<CapacityProfile> entries)
        => entries.OrderBy(entry => entry.CreatedUtc);

    /// <summary>
    /// Lists the capacity profiles.
    /// </summary>
    [Admin("resource-planning/capacity-profiles", "CapacityProfilesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new capacity profile.
    /// </summary>
    [Admin("resource-planning/capacity-profiles/create", "CapacityProfilesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new capacity profile.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("resource-planning/capacity-profiles/create", "CapacityProfilesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a capacity profile.
    /// </summary>
    /// <param name="id">The profile's id.</param>
    [Admin("resource-planning/capacity-profiles/edit/{id}", "CapacityProfilesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a capacity profile.
    /// </summary>
    /// <param name="id">The profile's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("resource-planning/capacity-profiles/edit/{id}", "CapacityProfilesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a capacity profile; the person then works their Staff contract or the site's default day.
    /// </summary>
    /// <param name="id">The profile's id.</param>
    [HttpPost]
    [Admin("resource-planning/capacity-profiles/delete/{id}", "CapacityProfilesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
