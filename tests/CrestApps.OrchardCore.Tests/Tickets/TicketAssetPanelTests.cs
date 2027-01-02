using System.Security.Claims;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Assets;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Tickets and the assets they affect (WP11-T04): the ticket page shows only the assets of the ticket's account (or
/// ones no account owns), each with its other recent tickets the person may view, and the asset page lists the tickets
/// that affect it that the person may view.
/// </summary>
public sealed class TicketAssetPanelTests
{
    [Fact]
    public async Task Panel_HidesOtherAccountAsset()
    {
        // Arrange: a ticket of acct-1 affecting its server, an internal router and another account's laptop.
        await using var harness = await AssetCmdbHarness.CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var server = await AssetCmdbHarness.AddAssetAsync(harness, type, "Server", asset => { asset.OwnerKind = AssetOwnerKind.Account; asset.OwnerId = "acct-1"; });
        var router = await AssetCmdbHarness.AddAssetAsync(harness, type, "Router");
        var laptop = await AssetCmdbHarness.AddAssetAsync(harness, type, "Laptop", asset => { asset.OwnerKind = AssetOwnerKind.Account; asset.OwnerId = "acct-2"; });
        var ticket = Ticket("t-1", "acct-1", server, router, laptop);
        var earlier = Ticket("t-0", "acct-1", server);
        var hidden = Ticket("t-secret", "acct-1", server);

        await harness.RunAsync(async services =>
        {
            var links = services.GetRequiredService<IRecordLinkStore>();

            foreach (var item in new[] { earlier, hidden, ticket })
            {
                foreach (var link in item.GetOrCreate<TicketPart>().Links)
                {
                    await links.AddAsync(new RecordLink { From = new RecordRef(TicketsConstants.RecordKind, item.ContentItemId), To = link.Record, Kind = link.Kind }, TestContext.Current.CancellationToken);
                }
            }
        });

        // Act
        var (items, onServer) = await harness.RunAsync(async services =>
        {
            var panel = Panel(services, ticket, earlier, hidden);

            return (await panel.GetItemsAsync(ticket, User(), TestContext.Current.CancellationToken), await panel.ListTicketsAsync(server.ItemId, User(), 10, TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert
        Assert.Equal(["Router", "Server"], items.Select(item => item.Asset.Name));
        Assert.Equal(["t-0"], items.Single(item => item.Asset.Name == "Server").RecentTickets.Select(other => other.ContentItemId));
        Assert.Equal(["t-1", "t-0"], onServer.Select(item => item.ContentItemId).OrderByDescending(id => id));
        Assert.False(TicketAssetPanel.IsVisible(laptop, "acct-1"));
        Assert.False(TicketAssetPanel.IsVisible(server, null));
        Assert.True(TicketAssetPanel.IsVisible(router, null));
    }

    private static TicketAssetPanel Panel(IServiceProvider services, params ContentItem[] tickets)
    {
        var contentManager = new Mock<IContentManager>();

        contentManager.Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => tickets.Where(item => ids.Contains(item.ContentItemId)).ToList());

        var access = new Mock<ITicketAccessService>();

        access.Setup(service => service.CanAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ContentItem>(), It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal _, ContentItem item, TicketOperation _, CancellationToken _) => item.ContentItemId != "t-secret");

        return new TicketAssetPanel(services.GetRequiredService<AssetStore>(), services.GetRequiredService<IRecordLinkStore>(), contentManager.Object, access.Object);
    }

    private static ContentItem Ticket(string id, string accountId, params Asset[] assets)
    {
        var item = new ContentItem { ContentItemId = id, ContentType = "Ticket", DisplayText = id, Latest = true };

        item.Apply(new TicketPart
        {
            Number = id,
            AccountId = accountId,
            Links = [.. assets.Select(asset => new TicketLink { Record = new RecordRef(AssetsConstants.RecordKind, asset.ItemId), Kind = TicketsCmdbConstants.LinkKinds.AffectsAsset })],
        });

        return item;
    }

    private static ClaimsPrincipal User()
        => CalendarTestHarness.User("ana", AssetsPermissions.ViewAssets.Name);
}
