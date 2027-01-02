using OrchardCore.ContentManagement;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tickets.Assets.Services;

/// <summary>
/// An asset a ticket affects, as the ticket page shows it.
/// </summary>
/// <param name="Asset">The asset.</param>
/// <param name="RecentTickets">Its recent other tickets the person may view.</param>
public sealed record TicketAssetItem(Asset Asset, IReadOnlyList<ContentItem> RecentTickets);
