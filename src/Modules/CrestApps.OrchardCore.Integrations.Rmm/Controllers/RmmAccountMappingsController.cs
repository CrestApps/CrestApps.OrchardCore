using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Integrations.Rmm.Controllers;

/// <summary>
/// Settings &gt; Integrations &gt; RMM Account Mappings.
/// </summary>
[Admin]
public sealed class RmmAccountMappingsController : CatalogAdminController<RmmAccountMapping>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAccountMappingsController"/> class.
    /// </summary>
    public RmmAccountMappingsController(
        ICatalogManager<RmmAccountMapping> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<RmmAccountMapping> displayManager,
        INotifier notifier,
        IHtmlLocalizer<RmmAccountMappingsController> htmlLocalizer,
        IStringLocalizer<RmmAccountMappingsController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => RmmPermissions.ManageIntegrations;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["RMM account mapping"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New RMM account mapping"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The organization is mapped. Its devices and alerts go to the account from the next sync or alert."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The account mapping has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The account mapping has been removed. The organization's alerts go to the triage desk again."];

    /// <inheritdoc/>
    protected override string GetName(RmmAccountMapping entry)
        => entry?.ExternalOrganizationName ?? entry?.ExternalOrganizationId;

    /// <inheritdoc/>
    protected override IEnumerable<RmmAccountMapping> OrderAll(IEnumerable<RmmAccountMapping> entries)
        => entries.OrderBy(entry => entry.ExternalOrganizationName ?? entry.ExternalOrganizationId, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Lists the mappings.</summary>
    [Admin("integrations/rmm/mappings", "RmmAccountMappingsIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>Shows the editor of a new mapping.</summary>
    [Admin("integrations/rmm/mappings/create", "RmmAccountMappingsCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>Saves a new mapping.</summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("integrations/rmm/mappings/create", "RmmAccountMappingsCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>Shows the editor of a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [Admin("integrations/rmm/mappings/edit/{id}", "RmmAccountMappingsEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>Saves a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("integrations/rmm/mappings/edit/{id}", "RmmAccountMappingsEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>Deletes a mapping.</summary>
    /// <param name="id">The mapping's id.</param>
    [HttpPost]
    [Admin("integrations/rmm/mappings/delete/{id}", "RmmAccountMappingsDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
