using CrestApps.OrchardCore.Tickets.Assets.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Drivers;

/// <summary>
/// The Tickets card of an asset's page: the tickets that affect it, newest first, that the person may view.
/// </summary>
internal sealed class AssetTicketsDisplayDriver : DisplayDriver<Asset>
{
    private const int MaxRows = 20;

    private readonly TicketAssetPanel _panel;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AssetTicketsDisplayDriver(TicketAssetPanel panel, IHttpContextAccessor httpContextAccessor)
    {
        _panel = panel;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> DisplayAsync(Asset asset, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin
            || string.IsNullOrEmpty(asset.ItemId)
            || _httpContextAccessor.HttpContext?.User is not { } user)
        {
            return null;
        }

        var tickets = await _panel.ListTicketsAsync(asset.ItemId, user, MaxRows, _httpContextAccessor.HttpContext.RequestAborted);

        return Initialize<AssetTicketsViewModel>("AssetTickets", model => model.Tickets = tickets)
            .Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:15");
    }
}
