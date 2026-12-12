using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Handlers;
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
    private const int MaxChoices = 200;

    private readonly TicketAssetPanel _panel;
    private readonly ITicketAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly AssetStore _assets;
    private readonly ILocalClock _localClock;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TicketAssetsDisplayDriver(
        TicketAssetPanel panel,
        ITicketAccessService access,
        IAuthorizationService authorizationService,
        AssetStore assets,
        ILocalClock localClock,
        IHttpContextAccessor httpContextAccessor)
    {
        _panel = panel;
        _access = access;
        _authorizationService = authorizationService;
        _assets = assets;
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

        var items = await _panel.ListAsync(part.ContentItem, user, cancellationToken);
        var canEdit = await _access.CanAsync(user, part.ContentItem, TicketOperation.Edit, cancellationToken);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var linked = items.Select(item => item.Asset.ItemId).ToHashSet(StringComparer.Ordinal);
        var choices = canEdit ? await ChoicesAsync(part.AccountId, cancellationToken) : [];

        return Initialize<TicketAssetsViewModel>("TicketPart_Assets", model =>
        {
            model.TicketId = part.ContentItem.ContentItemId;
            model.Items = items;
            model.CanEdit = canEdit;
            model.HasAccount = !string.IsNullOrEmpty(part.AccountId);
            model.Today = today;
            model.Choices = [.. choices.Where(asset => !linked.Contains(asset.ItemId)).Select(asset => new SelectListItem($"{asset.Name} ({asset.Number})", asset.ItemId))];
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:1.7");
    }

    // The account's own assets, then the business's own, by name, for the picker: a ticket never links to another
    // account's assets.
    private async Task<IReadOnlyList<Asset>> ChoicesAsync(string accountId, CancellationToken cancellationToken)
    {
        var account = string.IsNullOrEmpty(accountId) ? [] : await _assets.ListByOwnerAsync(AssetOwnerKind.Account, accountId, MaxChoices, cancellationToken);
        var internalAssets = await _assets.ListByOwnerAsync(AssetOwnerKind.Internal, null, MaxChoices, cancellationToken);

        return [.. account, .. internalAssets];
    }
}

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

/// <summary>
/// The Assets panel of the ticket page.
/// </summary>
public class TicketAssetsViewModel
{
    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the assets the ticket affects.
    /// </summary>
    public IReadOnlyList<TicketAssetItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the person may change the ticket's links.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket has an account, whose assets it can link.
    /// </summary>
    public bool HasAccount { get; set; }

    /// <summary>
    /// Gets or sets the account's assets not linked yet.
    /// </summary>
    public IReadOnlyList<SelectListItem> Choices { get; set; } = [];

    /// <summary>
    /// Gets or sets today, in the site's time zone, for the warranty.
    /// </summary>
    public DateOnly Today { get; set; }
}

/// <summary>
/// The Tickets card of an asset's page.
/// </summary>
public class AssetTicketsViewModel
{
    /// <summary>
    /// Gets or sets the tickets.
    /// </summary>
    public IReadOnlyList<ContentItem> Tickets { get; set; } = [];
}
