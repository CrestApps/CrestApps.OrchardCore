using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Drivers;
using CrestApps.OrchardCore.Integrations.Rmm.Endpoints;
using CrestApps.OrchardCore.Integrations.Rmm.Migrations;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Navigation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Registers RMM connections, account mappings, alerts and devices, their pages and the webhook endpoint.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RmmConstants.CollectionName));
        services.AddRmmCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingHandler>());
        services.AddIntegrationPermissions();
        services.AddIndexProvider<RmmConnectionIndexProvider>();
        services.AddIndexProvider<RmmAccountMappingIndexProvider>();
        services.AddIndexProvider<RmmAlertIndexProvider>();
        services.AddIndexProvider<RmmDeviceIndexProvider>();
        services.AddDataMigration<RmmMigrations>();
        services.AddDisplayDriver<RmmConnection, RmmConnectionDisplayDriver>();
        services.AddDisplayDriver<RmmAccountMapping, RmmAccountMappingDisplayDriver>();
        services.AddDisplayDriver<RmmAlert, RmmAlertDisplayDriver>();
        services.AddNavigationProvider<RmmAdminMenu>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddRmmWebhookEndpoint();
}
