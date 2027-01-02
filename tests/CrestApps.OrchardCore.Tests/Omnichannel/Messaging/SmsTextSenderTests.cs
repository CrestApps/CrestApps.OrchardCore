using System.Collections.Concurrent;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Rules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using Moq;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// Every text of the workspace asks the outbound rules with the purpose it has: an answer isn't judged as advertising,
/// and advertising can't pass as an answer.
/// </summary>
public sealed class SmsTextSenderTests
{
    [Theory]
    [InlineData(MessagingOutboundPurpose.Reply, true, null, ConsentPurposes.ConversationReply)]
    [InlineData(MessagingOutboundPurpose.Reply, false, null, ConsentPurposes.Marketing)]
    [InlineData(MessagingOutboundPurpose.Reply, false, "campaign-1", ConsentPurposes.Transactional)]
    [InlineData(MessagingOutboundPurpose.AutoReply, false, null, ConsentPurposes.ConversationReply)]
    [InlineData(MessagingOutboundPurpose.Broadcast, true, null, ConsentPurposes.Marketing)]
    [InlineData(MessagingOutboundPurpose.Broadcast, true, "campaign-1", ConsentPurposes.Transactional)]
    public async Task SendAsync_AsksWithThePurposeOfTheText(MessagingOutboundPurpose kind, bool wroteLately, string campaignId, string expected)
    {
        // Arrange
        var outbound = new TestOutbound();
        var sender = TestTexts.Sender(MessagingTestChannels.AcceptingDispatcher().Object, outbound, wroteLately, Campaigns());
        var message = Message();
        message.Purpose = kind;
        message.CampaignId = campaignId;

        // Act
        await sender.SendAsync(message, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, Assert.Single(outbound.Records).Request.Purpose);
    }

    [Fact]
    public async Task SendAsync_WhenTheRulesSayLater_IsHeldUntilThenAndSentOnce()
    {
        // Arrange
        var opensUtc = TestOutbound.NowUtc.AddHours(3);
        var dispatcher = MessagingTestChannels.AcceptingDispatcher();

        // Act
        var result = await TestTexts.Sender(dispatcher.Object, TestOutbound.Waiting(opensUtc)).SendAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.IsDeferred);
        Assert.Equal(opensUtc, result.RetryAfterUtc);
        dispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendAsync_WhenTheRulesRefuse_FailsForGood()
    {
        // Arrange
        var dispatcher = MessagingTestChannels.AcceptingDispatcher();

        // Act
        var result = await TestTexts.Sender(dispatcher.Object, TestOutbound.Refusing(OutboundReasonCodes.OptedOut)).SendAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(OmnichannelConstants.MessagingErrorCodes.NotPermitted, result.ErrorCode);
        Assert.False(OutboundDeliveryState.CanRetry(1, result.ErrorCode));
        dispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendAsync_OfTheSameAttemptAfterARestart_DoesNotSendTwice()
    {
        // Arrange
        var dispatcher = MessagingTestChannels.AcceptingDispatcher();
        var outbound = new TestOutbound();
        var message = Message();
        message.AttemptKey = OutboundDeliveryState.GetAttemptKey("message-1", 0);

        dispatcher
            .Setup(item => item.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .Returns(async (SmsMessage text, OutboundPermit permit, CancellationToken cancellationToken) =>
            {
                await outbound.Guarded(new RecordingSmsProvider()).OpenAsync(text, permit, cancellationToken);

                return MessageDispatchResult.Success("provider-1");
            });

        // Act
        var first = await TestTexts.Sender(dispatcher.Object, outbound).SendAsync(message, TestContext.Current.CancellationToken);
        var second = await TestTexts.Sender(dispatcher.Object, outbound).SendAsync(message, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        dispatcher.Verify(item => item.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendAsync_WhenTheRulesAddToTheText_TellsWhatWasSent()
    {
        // Act
        var result = await TestTexts
            .Sender(MessagingTestChannels.AcceptingDispatcher().Object, TestOutbound.Asking(OutboundObligationKinds.NameSender))
            .SendAsync(Message(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Acme: We open at nine.", result.SentBody);
    }

    [Fact]
    public async Task ABroadcastOverFourTimeZones_ReachesEachPersonOnce_InTheirOwnDay()
    {
        // Arrange
        // 404 is Atlanta, 312 Chicago, 303 Denver and 213 Los Angeles. It starts when only the first has woken up.
        var zones = new Dictionary<string, TimeZoneInfo>(StringComparer.Ordinal)
        {
            ["404"] = TimeZoneInfo.FindSystemTimeZoneById("America/New_York"),
            ["312"] = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"),
            ["303"] = TimeZoneInfo.FindSystemTimeZoneById("America/Denver"),
            ["213"] = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles"),
        };

        var places = new DefaultPhoneNumberPlaceService(new DefaultPhoneNumberService());
        var outbound = new TestOutbound(
            [new CallingHoursRule()],
            [
                new LocationFactSource([new NumberLocationEvidenceSource(places)], places, new DefaultPhoneNumberService()),
                new StubFactSource(
                    OutboundFact.Known(OutboundFactKeys.OwnHours, new OwnHoursFact()),
                    OutboundFact.Known(OutboundFactKeys.ConsentGrants, new ConsentGrantsFact())),
            ],
            nowUtc: new DateTime(2026, 11, 10, 14, 5, 0, DateTimeKind.Utc));

        var sent = new ConcurrentBag<(string To, TimeSpan LocalTime)>();
        var dispatcher = new Mock<ISmsDispatcher>();
        dispatcher
            .Setup(item => item.SendAsync(It.IsAny<SmsMessage>(), It.IsAny<OutboundPermit>(), It.IsAny<CancellationToken>()))
            .Callback((SmsMessage text, OutboundPermit _, CancellationToken _) =>
                sent.Add((text.To, TimeZoneInfo.ConvertTimeFromUtc(outbound.UtcNow, zones[text.To[2..5]]).TimeOfDay)))
            .ReturnsAsync(MessageDispatchResult.Success());

        var sender = TestTexts.Sender(dispatcher.Object, outbound);
        var waiting = Enumerable.Range(0, 1000)
            .Select(index => $"+1{zones.Keys.ElementAt(index % 4)}{200 + (index / 100)}{1000 + index}")
            .ToDictionary(number => number, _ => outbound.UtcNow, StringComparer.Ordinal);
        var moments = new List<DateTime>();

        // Act
        while (waiting.Count > 0)
        {
            outbound.UtcNow = waiting.Values.Min();
            moments.Add(outbound.UtcNow);

            foreach (var number in waiting.Where(item => item.Value <= outbound.UtcNow).Select(item => item.Key).ToArray())
            {
                var message = Message();
                message.Purpose = MessagingOutboundPurpose.Broadcast;
                message.ContactAddress = number;
                message.AttemptKey = OutboundDeliveryState.GetAttemptKey(number, 0);

                var result = await sender.SendAsync(message, TestContext.Current.CancellationToken);

                if (result.IsDeferred)
                {
                    waiting[number] = result.RetryAfterUtc.Value;
                }
                else
                {
                    Assert.True(result.Succeeded, result.GetErrorText());
                    waiting.Remove(number);
                }
            }

            Assert.True(moments.Count <= 4, "Each time zone opens once.");
        }

        // Assert
        Assert.Equal(1000, sent.Select(item => item.To).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(1000, sent.Count);
        Assert.True(moments.Count > 1, "Nobody had to wait.");
        Assert.All(sent, item => Assert.InRange(item.LocalTime, TimeSpan.FromHours(8), TimeSpan.FromHours(21)));
    }

    private static MessagingOutboundMessage Message()
        => new()
        {
            ServiceAddress = "+12125550199",
            ContactAddress = "+13055550101",
            Body = "We open at nine.",
        };

    private static ICatalog<OmnichannelCampaign> Campaigns()
    {
        var campaigns = new Mock<ICatalog<OmnichannelCampaign>>();
        campaigns
            .Setup(catalog => catalog.FindByIdAsync("campaign-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelCampaign { ItemId = "campaign-1", ContactPurpose = ConsentPurposes.Transactional, ContactPurposeSetBy = "user-1" });

        return campaigns.Object;
    }
}
