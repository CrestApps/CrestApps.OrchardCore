using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// The route values a conversation's "Back to the list" link uses, so going back keeps the list the agent narrowed.
/// </summary>
public sealed class InboxListRouteValuesTests
{
    [Fact]
    public void ListRouteValues_KeepsEveryFilterTheSearchAndThePage()
    {
        var inbox = new InboxViewModel
        {
            Filter = MessagingInboxFilter.Mine,
            ChannelFilter = "Email",
            UnreadOnly = true,
            AgentFilter = "agent-2",
            QueueFilter = "queue-1",
            CampaignFilter = "campaign-1",
            Search = "oldfield",
            Page = 3,
        };

        var values = inbox.ListRouteValues();

        Assert.Equal("mine", values["show"]);
        Assert.Equal("Email", values["channel"]);
        Assert.Equal("true", values["unread"]);
        Assert.Equal("agent-2", values["agent"]);
        Assert.Equal("queue-1", values["queue"]);
        Assert.Equal("campaign-1", values["campaign"]);
        Assert.Equal("oldfield", values["q"]);
        Assert.Equal("3", values["page"]);
    }

    [Fact]
    public void ListRouteValues_ForTheWholeListOnTheFirstPage_IsEmpty()
    {
        var values = new InboxViewModel().ListRouteValues();

        Assert.Empty(values);
    }

    [Fact]
    public void ListRouteValues_ForFavorites_KeepsTheFavoritesView()
    {
        var values = new InboxViewModel { ShowFavorites = true }.ListRouteValues();

        Assert.Equal("favorites", values["show"]);
    }
}
