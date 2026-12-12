using CrestApps.OrchardCore.Psa.Drivers;
using CrestApps.OrchardCore.Psa.Navigation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Psa;

/// <summary>
/// The PSA feature: Settings > PSA and its permission.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<PsaPermissionProvider>();
        services.AddSiteDisplayDriver<PsaSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PsaConstants.SettingsGroupId, PsaPermissions.ManagePsaSettings);
        services.AddNavigationProvider<PsaSettingsAdminMenu>();
    }
}
