using CrestApps.Core;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Rules;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Telnyx;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Telephony;

/// <summary>
/// The automated AI voice dialer's last step before a real phone rings: the call is placed to the activity's number,
/// from the activity's own caller id, tagged so the webhook loop knows which conversation it belongs to, and the
/// activity waits for the customer to answer. Confirmed live end to end.
/// </summary>
public sealed class VoiceOmnichannelProcessorTests
{
    private static readonly DateTime _now = new(2026, 9, 27, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task StartAsync_DialsThePreferredDestination_FromTheEndpointOnTheActivitysChannel()
    {
        // Arrange
        var activity = CreateActivity();
        var harness = new Harness();
        harness.AddEndpoint(OmnichannelConstants.Channels.Phone, "+15550001111");

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        var call = Assert.Single(harness.Calls);
        Assert.Equal("+15555550100", call.To);
        Assert.Equal("+15550001111", call.From);
    }

    [Theory]
    [InlineData(OmnichannelConstants.Channels.Sms)]
    [InlineData(null)]
    public async Task StartAsync_WhenTheEndpointIsNotOnThePhoneChannel_ShowsTheTenantsDefaultNumber(string endpointChannel)
    {
        // Arrange
        // An endpoint repointed at SMS, or deleted, is not a number this call may present: the call goes out on the
        // tenant's default outbound caller id instead.
        var activity = CreateActivity();
        var harness = new Harness();

        if (endpointChannel is not null)
        {
            harness.AddEndpoint(endpointChannel, "+19998887777");
        }

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        var call = Assert.Single(harness.Calls);
        Assert.Equal("+15555550100", call.To);
        Assert.Equal(Harness.DefaultCallerId, call.From);
    }

    [Fact]
    public async Task StartAsync_TagsTheCallWithTheAiVoiceIntentAndTheActivity_AndAwaitsTheCustomer()
    {
        // Arrange
        // The webhook loop finds the conversation from the call's client state alone; without the intent and the activity
        // the call rings, and nothing ever speaks on it.
        var activity = CreateActivity();
        var harness = new Harness();

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        var call = Assert.Single(harness.Calls);
        Assert.Equal(TelnyxOutboundBridgeState.AiVoiceLegIntent, call.ClientState.Intent);
        Assert.Equal("activity-1", call.ClientState.ActivityId);
        Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, activity.Status);
    }

    [Fact]
    public async Task StartAsync_OpensTheConversationsAiSession_Once()
    {
        // Arrange
        var activity = CreateActivity();
        var harness = new Harness();

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        var session = Assert.Single(harness.SavedSessions);
        Assert.Equal(session.SessionId, activity.AISessionId);
        Assert.Equal("profile-1", session.ProfileId);
        Assert.Equal(_now, session.CreatedUtc);
    }

    [Fact]
    public async Task StartAsync_KeepsTheAiSessionTheActivityAlreadyHas()
    {
        // Arrange
        // A retried activity carries on the conversation it already had; a second session would start the assistant over
        // with no memory of it.
        var activity = CreateActivity();
        activity.AISessionId = "session-existing";
        var harness = new Harness();

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(harness.SavedSessions);
        Assert.Equal("session-existing", activity.AISessionId);
        Assert.Single(harness.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task StartAsync_WithNoDestination_Throws_AndPlacesNoCall(string destination)
    {
        // Arrange
        var activity = CreateActivity();
        activity.PreferredDestination = destination;
        var harness = new Harness();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken));

        Assert.Empty(harness.Calls);
        Assert.Empty(harness.SavedSessions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task StartAsync_WhenTheCallIsNotPlaced_Throws_AndDoesNotAwaitTheCustomer(string callControlId)
    {
        // Arrange
        // A call Telnyx never placed must fail the activity's attempt, not leave it waiting for an answer that never comes.
        var activity = CreateActivity();
        var harness = new Harness { CallControlId = callControlId };

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken));

        Assert.Equal(ActivityStatus.NotStated, activity.Status);
    }

    [Fact]
    public async Task StartAsync_TellsTheConversationWhatItHasToSay()
    {
        // Arrange
        var activity = CreateActivity();
        var harness = new Harness { Outbound = new TestOutbound(new VoiceDisclosureRule()) };

        // Act
        await harness.CreateProcessor().StartAsync(activity, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(activity.TryGet<OutboundCallDuties>(out var duties));
        Assert.Contains(OutboundObligationKinds.DiscloseArtificialVoice, duties.Kinds);
        var record = Assert.Single(harness.Outbound.Records);
        Assert.Equal(record.AttemptKey, duties.AttemptKey);
        Assert.Equal(OmnichannelOutboundSources.AIVoice, record.Request.SourceKey);
    }

    [Theory]
    [InlineData(OutboundReasonCodes.OptedOut, OutboundReasonCodes.OptedOut)]
    [InlineData(OutboundReasonCodes.NumberNotInService, OmnichannelConstants.TerminalReasons.NumberNotInService)]
    public async Task StartAsync_WhenThePersonMayNeverBeCalled_IsRefusedForGood(string reason, string terminalReason)
    {
        // Arrange
        var harness = new Harness { Outbound = TestOutbound.Refusing(reason) };

        // Act
        var exception = await Assert.ThrowsAsync<OmnichannelActivityRefusedException>(
            () => harness.CreateProcessor().StartAsync(CreateActivity(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(terminalReason, exception.TerminalReasonCode);
        Assert.Empty(harness.Calls);
        Assert.Empty(harness.SavedSessions);
    }

    [Fact]
    public async Task StartAsync_WhenSomethingHasToBeRepairedFirst_WaitsAnHour()
    {
        // Arrange
        var harness = new Harness { Outbound = TestOutbound.Refusing(OutboundReasonCodes.ConsentMissing) };

        // Act
        var exception = await Assert.ThrowsAsync<OmnichannelActivityDeferredException>(
            () => harness.CreateProcessor().StartAsync(CreateActivity(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(TestOutbound.NowUtc.AddHours(1), exception.RetryAtUtc);
        Assert.Empty(harness.Calls);
    }

    // A run that stopped after the call was placed and before the activity was saved starts the same activity again.
    [Fact]
    public async Task StartAsync_OfACallThatWasPlacedBefore_RingsNobodyTwice()
    {
        // Arrange
        var harness = new Harness();
        await harness.CreateProcessor().StartAsync(CreateActivity(), TestContext.Current.CancellationToken);
        var again = CreateActivity();

        // Act
        await harness.CreateProcessor().StartAsync(again, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(harness.Calls);
        Assert.Equal(ActivityStatus.AwaitingCustomerAnswer, again.Status);
    }

    private static OmnichannelActivity CreateActivity()
        => new()
        {
            ItemId = "activity-1",
            Channel = OmnichannelConstants.Channels.Phone,
            ChannelEndpointId = "endpoint-1",
            PreferredDestination = "+15555550100",
            AIProfileId = "profile-1",
            InteractionType = ActivityInteractionType.Automated,
            Status = ActivityStatus.NotStated,
        };

    private sealed class Harness
    {
        public const string DefaultCallerId = "+15550009999";

        private readonly Mock<ICatalog<OmnichannelChannelEndpoint>> _endpoints = new();
        private readonly Mock<ICatalog<OmnichannelCampaign>> _campaigns = new();

        public TestOutbound Outbound { get; set; } = new();

        public List<(string To, string From, TelnyxOutboundBridgeState ClientState)> Calls { get; } = [];

        public List<AIChatSession> SavedSessions { get; } = [];

        public string CallControlId { get; set; } = "ctrl-1";

        public void AddEndpoint(string channel, string value)
            => _endpoints
                .Setup(catalog => catalog.FindByIdAsync("endpoint-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OmnichannelChannelEndpoint { ItemId = "endpoint-1", Channel = channel, Value = value });

        public VoiceOmnichannelProcessor CreateProcessor()
        {
            var voiceClient = new Mock<ITelnyxVoiceAgentClient>();
            voiceClient
                .Setup(client => client.OriginateAsync(It.IsAny<OutboundLeg>(), It.IsAny<string>(), It.IsAny<TelnyxOutboundBridgeState>(), It.IsAny<CancellationToken>()))
                .Callback<OutboundLeg, string, TelnyxOutboundBridgeState, CancellationToken>((leg, from, clientState, _) => Calls.Add((leg.Endpoint, from, clientState)))
                .Returns<OutboundLeg, string, TelnyxOutboundBridgeState, CancellationToken>(async (leg, from, _, token) =>
                {
                    // As the real client does before anything is sent.
                    await Outbound.Guard.UseAsync(leg, ConsentChannels.Phone, PhoneNumber.TryFromE164(from, out var shown) ? shown : default, token);

                    return CallControlId;
                });

            var chatSessions = new Mock<IAIChatSessionManager>();
            chatSessions
                .Setup(manager => manager.SaveAsync(It.IsAny<AIChatSession>(), It.IsAny<CancellationToken>()))
                .Callback<AIChatSession, CancellationToken>((session, _) => SavedSessions.Add(session))
                .Returns(Task.CompletedTask);

            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(_now);

            return new VoiceOmnichannelProcessor(
                voiceClient.Object,
                Outbound.Gate,
                Outbound.Describer,
                new ActivityOutboundRequests(_campaigns.Object),
                new TestOptionsMonitor<TelnyxOptions>(new TelnyxOptions { DefaultOutboundCallerId = DefaultCallerId }),
                _endpoints.Object,
                chatSessions.Object,
                clock.Object,
                NullLogger<VoiceOmnichannelProcessor>.Instance);
        }
    }
}
