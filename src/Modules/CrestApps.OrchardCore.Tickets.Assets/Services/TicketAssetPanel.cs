using System.Security.Claims;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Services;

/// <summary>
/// Builds what the ticket page and the asset page show of the links between tickets and the assets they affect. An
/// asset another account owns is never shown on a ticket, and a ticket the person may not view is never shown on an
/// asset.
/// </summary>
public sealed class TicketAssetPanel
{
    private const int RecentTickets = 5;

    private readonly AssetStore _assets;
    private readonly IRecordLinkStore _links;
    private readonly IContentManager _contentManager;
    private readonly ITicketAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketAssetPanel"/> class.
    /// </summary>
    /// <param name="assets">The asset store.</param>
    /// <param name="links">The record links store.</param>
    /// <param name="contentManager">The content manager, for the tickets.</param>
    /// <param name="access">The ticket access service.</param>
    public TicketAssetPanel(AssetStore assets, IRecordLinkStore links, IContentManager contentManager, ITicketAccessService access)
    {
        _assets = assets;
        _links = links;
        _contentManager = contentManager;
        _access = access;
    }

    /// <summary>
    /// Returns whether an asset may be shown on, or linked to, a ticket of an account: an asset an account owns belongs
    /// to that account's tickets only.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="ticketAccountId">The ticket's account, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public static bool IsVisible(Asset asset, string ticketAccountId)
        => asset is not null && (asset.OwnerKind != AssetOwnerKind.Account || string.Equals(asset.OwnerId, ticketAccountId, StringComparison.Ordinal));

    /// <summary>
    /// Lists the assets a ticket affects that may be shown on it, each with its recent other tickets.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="user">The person reading.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The assets.</returns>
    public async Task<IReadOnlyList<TicketAssetItem>> ListAsync(ContentItem ticket, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var part = ticket.GetOrCreate<TicketPart>();
        var ids = (part.Links ?? [])
            .Where(link => string.Equals(link.Kind, TicketsCmdbConstants.LinkKinds.AffectsAsset, StringComparison.OrdinalIgnoreCase)
                && string.Equals(link.Record.Kind, AssetsConstants.RecordKind, StringComparison.OrdinalIgnoreCase))
            .Select(link => link.Record.Id)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var items = new List<TicketAssetItem>();

        foreach (var asset in (await _assets.GetAsync(ids, cancellationToken)).Where(asset => IsVisible(asset, part.AccountId)).OrderBy(asset => asset.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var others = (await ListTicketsAsync(asset.ItemId, user, RecentTickets + 1, cancellationToken))
                .Where(other => other.ContentItemId != ticket.ContentItemId)
                .Take(RecentTickets)
                .ToList();

            items.Add(new TicketAssetItem(asset, others));
        }

        return items;
    }

    /// <summary>
    /// Lists the tickets that affect an asset, newest first, that a person may view.
    /// </summary>
    /// <param name="assetId">The asset.</param>
    /// <param name="user">The person reading.</param>
    /// <param name="take">The most to list.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The tickets.</returns>
    public async Task<IReadOnlyList<ContentItem>> ListTicketsAsync(string assetId, ClaimsPrincipal user, int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(assetId) || user is null || take <= 0)
        {
            return [];
        }

        var links = await _links.ListToAsync(AssetsConstants.RecordKind, assetId, TicketsCmdbConstants.LinkKinds.AffectsAsset, cancellationToken);
        var ticketIds = links
            .Where(link => string.Equals(link.From.Kind, TicketsConstants.RecordKind, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(link => link.CreatedUtc)
            .Select(link => link.From.Id)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ticketIds.Length == 0)
        {
            return [];
        }

        var visible = new List<ContentItem>();
        var tickets = (await _contentManager.GetAsync(ticketIds, VersionOptions.Latest)).ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);

        foreach (var id in ticketIds)
        {
            if (tickets.TryGetValue(id, out var item) && item.Has<TicketPart>() && await _access.CanAsync(user, item, TicketOperation.ViewAssigned, cancellationToken))
            {
                visible.Add(item);

                if (visible.Count >= take)
                {
                    break;
                }
            }
        }

        return visible;
    }
}

/// <summary>
/// An asset a ticket affects, as the ticket page shows it.
/// </summary>
/// <param name="Asset">The asset.</param>
/// <param name="RecentTickets">Its recent other tickets the person may view.</param>
public sealed record TicketAssetItem(Asset Asset, IReadOnlyList<ContentItem> RecentTickets);
