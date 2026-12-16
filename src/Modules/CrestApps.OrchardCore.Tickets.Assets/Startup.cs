using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Assets.Drivers;
using CrestApps.OrchardCore.Tickets.Assets.Endpoints;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets;

/// <summary>
/// Registers Tickets Assets: the link kind from a ticket to the assets it affects, the Assets panel of the ticket page
/// and the Tickets card of the asset page.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordLinkKind(
            TicketsCmdbConstants.LinkKinds.AffectsAsset,
            TicketsCmdbConstants.LinkKinds.AffectedByTicket,
            LocalizationSource.Create<Startup>("Affects"),
            LocalizationSource.Create<Startup>("Affected by"));
        services.TryAddScoped<TicketAssetPanel>();
        services.AddContentPart<TicketPart>()
            .UseDisplayDriver<TicketAssetsDisplayDriver>();
        services.AddDisplayDriver<Asset, AssetTicketsDisplayDriver>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddTicketAssetSearchEndpoints();
}
