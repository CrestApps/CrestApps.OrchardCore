using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewComponents;

/// <summary>
/// Shows the child tenants a record owns on the record's own page. Other modules invoke it by name
/// (<c>OwnerChildTenants</c>) with the kind and the ID of the record, from a view of a startup that requires the Parent
/// Tenant feature. It renders nothing when the record owns none or the user may not see child tenants, so the caller
/// needs no check of its own beyond the one for its record.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Parent)]
public sealed class OwnerChildTenantsViewComponent : ViewComponent
{
    private readonly ChildTenantEntryStore _entryStore;
    private readonly ChildTenantOwnerService _ownerService;
    private readonly ITenantHierarchyBroker _broker;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly IAuthorizationService _authorizationService;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnerChildTenantsViewComponent"/> class.
    /// </summary>
    /// <param name="entryStore">The registry store.</param>
    /// <param name="ownerService">The service that reads the records child tenants belong to.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="labelsProvider">The labels provider.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="shellSettings">The settings of the parent tenant.</param>
    public OwnerChildTenantsViewComponent(
        ChildTenantEntryStore entryStore,
        ChildTenantOwnerService ownerService,
        ITenantHierarchyBroker broker,
        HierarchyLabelsProvider labelsProvider,
        IAuthorizationService authorizationService,
        ShellSettings shellSettings)
    {
        _entryStore = entryStore;
        _ownerService = ownerService;
        _broker = broker;
        _labelsProvider = labelsProvider;
        _authorizationService = authorizationService;
        _shellSettings = shellSettings;
    }

    /// <summary>
    /// Renders the child tenants of a record.
    /// </summary>
    /// <param name="kind">The kind of the record.</param>
    /// <param name="id">The ID of the record in its kind.</param>
    public async Task<IViewComponentResult> InvokeAsync(string kind, string id)
    {
        var owner = _ownerService.Normalize(new RecordRef(kind, id));

        if (owner.IsEmpty ||
            !_shellSettings.IsParentTenant() ||
            !await _authorizationService.AuthorizeAsync(HttpContext.User, TenantHierarchyPermissions.ViewChildTenants))
        {
            return Content(string.Empty);
        }

        var children = new List<ChildTenantInfo>();

        foreach (var entry in await _entryStore.ListByOwnerAsync(owner))
        {
            if (await _broker.GetChildAsync(entry.EntryId) is { } info)
            {
                children.Add(info);
            }
        }

        if (children.Count == 0)
        {
            return Content(string.Empty);
        }

        return View(new OwnerChildTenantsViewModel
        {
            ChildTenants = children,
            Labels = _labelsProvider.GetLabels(),
            CanManage = await _authorizationService.AuthorizeAsync(HttpContext.User, TenantHierarchyPermissions.ManageChildTenants),
        });
    }
}
