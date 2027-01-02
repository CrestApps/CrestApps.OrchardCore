using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Resources.Endpoints;
using CrestApps.OrchardCore.Resources.Migrations;
using CrestApps.OrchardCore.Resources.Services;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddResourceConfiguration<ResourceManagementOptionsConfiguration>();

        // The filters at the end of an admin list's toolbar, with an alternate per list.
        services.AddShapeTableProvider<AdminListFiltersShapeTableProvider>();
        services.AddRecordDirectory();
        services.AddPartyDirectory();

        // Typed links between records of any modules: the collection, its index and its table, kept here beside the
        // record picker so every module that links records shares them.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RecordLinkConstants.CollectionName));
        services.AddDataMigration<RecordLinkMigrations>()
            .AddIndexProvider<RecordLinkIndexProvider>();
        services.AddRecordLinks();
        services.AddPermissionProvider<RecordLinkPermissionProvider>();
    }

    /// <inheritdoc />
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddRecordSearchEndpoint();
        routes.AddPartySearchEndpoint();
        routes.AddSessionEndpoints();
    }
}
