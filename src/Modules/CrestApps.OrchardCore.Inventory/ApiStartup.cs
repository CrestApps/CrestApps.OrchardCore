using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

[Feature(InventoryConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapInventoryApi();
        routes.MapInventoryAdminApi();
    }
}
