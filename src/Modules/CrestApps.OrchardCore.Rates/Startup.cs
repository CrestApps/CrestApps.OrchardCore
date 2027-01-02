using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Drivers;
using CrestApps.OrchardCore.Rates.Migrations;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Navigation;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Registers work roles and rate cards, their pages and the rate resolver.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RatesConstants.CollectionName));
        services.AddRatesCore();

        // The rules of work roles and rate cards belong to the feature that imports them, so a recipe and the editor
        // check the same set.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardHandler>());
        services.AddHttpContextAccessor();
        services.AddPermissionProvider<RatesPermissionsProvider>();
        services.AddIndexProvider<WorkRoleIndexProvider>();
        services.AddIndexProvider<RateCardIndexProvider>();
        services.AddDataMigration<RatesMigrations>();
        services.AddDisplayDriver<WorkRole, WorkRoleDisplayDriver>();
        services.AddDisplayDriver<RateCard, RateCardDisplayDriver>();
        services.AddScoped<RateGridAxes>();
        services.AddDisplayDriver<StaffMember, StaffWorkRoleDisplayDriver>();
        services.AddPartyDirectory();
        services.AddRateScope<PartyRateScopeProvider>(RatesConstants.ScopeKinds.Party, LocalizationSource.Create<Startup>("Account"), RateScopeOrders.Party);
        services.AddTimeEntryDefaultsProvider<StaffWorkRoleTimeEntryDefaults>();
        services.AddScoped<ITimeEntryWorkRoles, TimeEntryWorkRoles>();
        services.AddNavigationProvider<RatesAdminMenu>();
    }
}

/// <summary>
/// Provides the Rates permissions.
/// </summary>
internal sealed class RatesPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        RatesPermissions.ManageRates,
        RatesPermissions.ViewBillRates,
        RatesPermissions.ViewCostRates,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
