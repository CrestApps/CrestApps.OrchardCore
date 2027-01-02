using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Serial and lot tracking: the serial numbers and lots recorded on receipt and issue, their pages under Commerce ›
/// Serial Numbers, and the issue of stock.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
public sealed class TrackingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddStockTrackingCore();
        services.AddAdminLists();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TrackedUnit>, TrackedUnitHandler>());
        services.AddIndexProvider<TrackedUnitIndexProvider>();
        services.AddDataMigration<TrackedUnitMigrations>();
        services.AddDisplayDriver<TrackedUnit, TrackedUnitDisplayDriver>();
        services.AddDisplayDriver<TrackedUnitEditViewModel, TrackedUnitEditDisplayDriver>();
        services.AddNavigationProvider<TrackedUnitsAdminMenu>();
        services.AddOptions<SerialNumberSearchOptions>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddSerialNumberSearchEndpoint();
}
