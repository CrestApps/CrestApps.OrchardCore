using System.Security.Claims;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Moq;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// Tests who the check of a broadcast lists.
/// </summary>
public sealed class BroadcastPreviewSourceTests
{
    [Fact]
    public async Task ABroadcast_ListsEachRecipientOnce_AsTheBroadcastWillAskForThem()
    {
        // Arrange
        var broadcast = CreateBroadcast();
        broadcast.ContactPurpose = ConsentPurposes.Informational;
        broadcast.ContactPurposeSetBy = "ann";
        broadcast.Recipients = ["+13055550101", "+13055550102", "+13055550101"];
        var source = CreateSource(broadcast);

        // Act
        var first = await source.GetPageAsync(broadcast.ItemId, cursor: null, 2, TestContext.Current.CancellationToken);
        var second = await source.GetPageAsync(broadcast.ItemId, first.NextCursor, 2, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["+13055550101", "+13055550102"], first.Contacts.Select(contact => contact.Request.Destination.Value));
        Assert.Empty(second.Contacts);
        Assert.Null(second.NextCursor);
        Assert.All(first.Contacts, contact => Assert.Equal(
            (MessagingOutboundSources.Broadcast, ConsentPurposes.Informational, "ann", "+15553334444", "contact-1", null),
            (contact.Request.SourceKey, contact.Request.Purpose, contact.Request.PurposeClaimedBy, contact.Request.CallerId.Value, contact.Request.Party?.Id, contact.Request.AttemptKey)));
    }

    [Fact]
    public async Task ABroadcastWhoseAudienceIsGone_SaysSo()
    {
        // Arrange
        var broadcast = CreateBroadcast();
        broadcast.AudienceProvider = "MailingLists";

        // Act
        var page = await CreateSource(broadcast).GetPageAsync(broadcast.ItemId, cursor: null, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(page.Problem);
    }

    [Theory]
    [InlineData(OmnichannelConstants.Channels.Sms, true, true)]
    [InlineData(OmnichannelConstants.Channels.Email, true, false)]
    [InlineData(OmnichannelConstants.Channels.Sms, false, false)]
    public async Task OnlyABroadcastOfTexts_IsShown_ToPeopleWhoSendBroadcasts(string channel, bool isSender, bool isFound)
    {
        // Arrange
        var broadcast = CreateBroadcast();
        broadcast.Channel = channel;

        // Act
        var subject = await CreateSource(broadcast, isSender).FindAsync(new ClaimsPrincipal(), broadcast.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isFound, subject is not null);
    }

    private static MessagingBroadcast CreateBroadcast()
        => new()
        {
            ItemId = "broadcast-1",
            Name = "Holiday hours",
            Channel = OmnichannelConstants.Channels.Sms,
            ServiceAddress = "+15553334444",
            Body = "We are closed on Friday.",
        };

    private static BroadcastPreviewSource CreateSource(MessagingBroadcast broadcast, bool isSender = true)
    {
        var store = new Mock<IMessagingBroadcastStore>();
        store.Setup(item => item.FindByIdAsync(broadcast.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(broadcast);
        var contacts = new Mock<IMessagingContactResolver>();
        contacts.Setup(item => item.ResolveContactContentItemIdAsync(OmnichannelConstants.Channels.Sms, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("contact-1");

        return new BroadcastPreviewSource(
            store.Object,
            new MessagingBroadcastRuns([]),
            [new MessagingBroadcastAudienceSource(store.Object)],
            contacts.Object,
            new DefaultPhoneNumberService(),
            new FakeAuthorizationService((permission, _) => isSender && permission == MessagingPermissions.SendGroupMessages),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<LinkGenerator>(),
            new PassThroughStringLocalizer<BroadcastPreviewSource>());
    }
}
