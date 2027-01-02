using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Core.Handlers;
using CrestApps.OrchardCore.Banking.EftOrigination.Drivers;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Navigation;
using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using CrestApps.OrchardCore.Banking.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Registers EFT originators, their pages and the file formats.
/// </summary>
[Feature(EftOriginationConstants.Features.EftOrigination)]
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEftOriginationCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<EftOriginatorProfile>, EftOriginatorProfileHandler>());
        services.AddHttpContextAccessor();
        services.AddDisplayDriver<EftOriginatorProfile, EftOriginatorProfileDisplayDriver>();
        services.AddDisplayDriver<EftOriginatorProfile, Cpa005OriginatorDisplayDriver>();
        services.AddDisplayDriver<EftFileNumberViewModel, EftFileNumberDisplayDriver>();
        services.AddDisplayDriver<BankAccount, BankAccountEftOriginatorDisplayDriver>();
        services.AddPermissionProvider<EftOriginationPermissionProvider>();
        services.AddNavigationProvider<EftOriginationAdminMenu>();
    }
}
