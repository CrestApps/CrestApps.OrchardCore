using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Drivers;

/// <summary>
/// The Assets panel of the ticket page: the assets the ticket affects, with their warranty and recent tickets, and a
/// form to link another asset of the ticket's account.
/// </summary>
internal sealed class TicketAssetsDisplayDriver : ContentPartDisplayDriver<TicketPart>
{
    private readonly TicketAssetPanel _panel;
    private readonly ITicketAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TicketAssetsDisplayDriver(
        TicketAssetPanel panel,
        ITicketAccessService access,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IHttpContextAccessor httpContextAccessor)
    {
        _panel = panel;
        _access = access;
        _authorizationService = authorizationService;
        _localClock = localClock;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> DisplayAsync(TicketPart part, BuildPartDisplayContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var cancellationToken = _httpContextAccessor.HttpContext?.RequestAborted ?? default;

        if (context.DisplayType != TicketsConstants.DisplayTypes.DetailAdmin
            || user is null
            || !await _authorizationService.AuthorizeAsync(user, AssetsPermissions.ViewAssets))
        {
            return null;
        }

        var items = await _panel.GetItemsAsync(part.ContentItem, user, cancellationToken);
        var canEdit = await _access.CanAsync(user, part.ContentItem, TicketOperation.Edit, cancellationToken);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return Initialize<TicketAssetsViewModel>("TicketPart_Assets", model =>
        {
            model.TicketId = part.ContentItem.ContentItemId;
            model.Items = items;
            model.CanEdit = canEdit;
            model.HasAccount = !string.IsNullOrEmpty(part.AccountId);
            model.Today = today;
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:1.7");
    }
}
