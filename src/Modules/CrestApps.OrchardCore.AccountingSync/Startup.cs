using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.BackgroundTasks;
using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Drivers;
using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Migrations;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Navigation;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Webhooks.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options =>
        {
            options.Collections.Add(AccountingSyncConstants.CollectionName);
            options.Collections.Add(AccountingSyncConstants.LogCollectionName);
        });

        services.AddAccountingSyncCore();

        // The mappings' rules, in the feature that carries their recipe step, so recipes and the editor enforce the same set.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AccountingMapping>, AccountingMappingHandler>());
        services.AddHttpContextAccessor();
        services.AddIntegrationPermissions();
        services.AddPermissionProvider<AccountingSyncPermissionsProvider>();
        services.AddIndexProvider<AccountingMappingIndexProvider>();
        services.AddIndexProvider<AccountingSyncEntryIndexProvider>();
        services.AddDataMigration<AccountingSyncMigrations>();
        services.AddDisplayDriver<AccountingMapping, AccountingMappingDisplayDriver>();
        services.AddDisplayDriver<AccountingSyncEntry, AccountingSyncEntryDisplayDriver>();
        services.AddSiteDisplayDriver<AccountingSyncSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(AccountingSyncConstants.SettingsGroupId, AccountingSyncPermissions.ManageIntegrations);
        services.AddNavigationProvider<AccountingSyncAdminMenu>();
        services.AddSingleton<IBackgroundTask, AccountingSyncBackgroundTask>();
        services.AddSingleton<IBackgroundTask, AccountingPrepaidUsageBackgroundTask>();
        services.AddWebhookSignatureValidator(AccountingWebhookEndpoint.Sha256Base64);

        // The mapping editor's customer picker searches the parties of the site's features.
        services.AddPartyDirectory();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddAccountingWebhookEndpoint();
        routes.AddAccountingRecordSearchEndpoints();
    }
}

internal sealed class AccountingSyncPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AccountingSyncPermissions.ManageAccountingSync,
        AccountingSyncPermissions.ViewAccountingSyncLog,
        AccountingSyncPermissions.ViewAccountingFinancials,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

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
