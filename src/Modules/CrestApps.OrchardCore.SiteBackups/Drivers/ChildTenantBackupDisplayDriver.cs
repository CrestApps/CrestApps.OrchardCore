using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using CrestApps.OrchardCore.TenantHierarchy.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.SiteBackups.Drivers;

/// <summary>
/// Shows in the list of child tenants when each was last backed up, and says so when that is too long ago.
/// </summary>
internal sealed class ChildTenantBackupDisplayDriver : DisplayDriver<ChildTenantListItem>
{
    private readonly ChildTenantBackupConsole _console;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildTenantBackupDisplayDriver"/> class.
    /// </summary>
    /// <param name="console">Describes the backups.</param>
    /// <param name="httpContextAccessor">The request.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public ChildTenantBackupDisplayDriver(
        ChildTenantBackupConsole console,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _console = console;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(ChildTenantListItem item, BuildDisplayContext context)
    {
        if (_httpContextAccessor.HttpContext is not { } http ||
            !await _authorizationService.AuthorizeAsync(http.User, SiteBackupsPermissions.ManageSiteBackups) ||
            await _console.DescribeAsync(item.Info, http.RequestAborted) is not { } model)
        {
            return null;
        }

        return Combine(
            View("ChildTenantBackup_Newest_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:10")
                .RenderWhen(() => Task.FromResult(model.NewestUtc is not null)),
            View("ChildTenantBackup_Problem_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:10")
                .RenderWhen(() => Task.FromResult(model.HasFailed || model.IsOverdue)),
            View("ChildTenantBackup_ActionsMenu_SummaryAdmin", model)
                .Location("ActionsMenu:5"));
    }
}
