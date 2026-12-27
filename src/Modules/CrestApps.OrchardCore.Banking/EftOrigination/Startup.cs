using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.EftOrigination.Drivers;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Registers direct deposit in Canada: EFT originators, their pages and the bank file (CPA Standard 005) provider.
/// </summary>
[Feature(DisbursementsConstants.Features.EftDirectDeposit)]
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEftOriginationCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<EftOriginatorProfile>, EftOriginatorProfileHandler>());
        services.AddDisplayDriver<EftOriginatorProfile, EftOriginatorProfileDisplayDriver>();
        services.AddPermissionProvider<EftOriginationPermissionProvider>();
        services.AddNavigationProvider<EftOriginationAdminMenu>();
    }
}
