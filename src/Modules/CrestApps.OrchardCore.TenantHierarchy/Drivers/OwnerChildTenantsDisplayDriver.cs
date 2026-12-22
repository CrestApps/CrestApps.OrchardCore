using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Drivers;

/// <summary>
/// Shows the child tenants a content item owns on its admin page. An account shows them in its Service tab, where a
/// card outside the tabs would get a tab of its own.
/// </summary>
internal sealed class OwnerChildTenantsDisplayDriver : ContentDisplayDriver
{
    private readonly ChildTenantEntryStore _entryStore;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ShellSettings _shellSettings;

    public OwnerChildTenantsDisplayDriver(
        ChildTenantEntryStore entryStore,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ShellSettings shellSettings)
    {
        _entryStore = entryStore;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _shellSettings = shellSettings;
    }

    public override async Task<IDisplayResult> DisplayAsync(ContentItem contentItem, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin || !_shellSettings.IsParentTenant())
        {
            return null;
        }

        var owner = new RecordRef(RecordKinds.ContentItem, contentItem.ContentItemId);

        if (_httpContextAccessor.HttpContext?.User is not { } user ||
            !await _authorizationService.AuthorizeAsync(user, TenantHierarchyPermissions.ViewChildTenants) ||
            (await _entryStore.ListByOwnerAsync(owner)).Count == 0)
        {
            return null;
        }

        return Initialize<OwnerChildTenantsCardViewModel>("OwnerChildTenantsCard", model =>
        {
            model.Kind = owner.Kind;
            model.Id = owner.Id;
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, contentItem.Has<AccountPart>()
            ? AccountPageTabs.Location(AccountPageTabs.Service, "3")
            : "Content:23");
    }
}
