using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Tests.OutboundRules;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Voice;

/// <summary>
/// What the outbound rules ask an AI's call to say, and what they don't let it do.
/// </summary>
public sealed partial class VoiceAgentConversationLoopTests
{
    [Fact]
    public async Task ACallWithADutyToSayItIsAnAI_SaysSoBeforeAnythingElse_AndReportsIt()
    {
        // Arrange
        var harness = new LoopHarness();
        harness.DisclosureProviders.Add(new FixedDisclosureProvider(Disclosure));
        var attemptKey = Owe(harness, OutboundObligationKinds.DiscloseArtificialVoice, OutboundObligationKinds.DiscloseRecording);

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Answered, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("Hello, this is an AI assistant calling for Acme. " + Disclosure, Assert.Single(harness.Media.Spoken), StringComparison.Ordinal);
        Assert.Equal(
            [OutboundObligationKinds.DiscloseArtificialVoice, OutboundObligationKinds.DiscloseRecording],
            TestOutbound.Allowing.Records.Single(record => record.AttemptKey == attemptKey).DoneObligations.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ARecordingDutyOfASiteWithoutWordsOfItsOwn_IsStillMet()
    {
        // Arrange
        var harness = new LoopHarness();
        Owe(harness, OutboundObligationKinds.RecordingConsentOfAll);

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Answered, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("This call is recorded. ", Assert.Single(harness.Media.Spoken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALiveSession_IsGivenTheWholeNotice_AndIsOnlyBelievedWhenItSaidIt()
    {
        // Arrange
        var spoke = new LoopHarness();
        spoke.UseRealtime();
        var spokeKey = Owe(spoke, OutboundObligationKinds.DiscloseArtificialVoice);
        spoke.Realtime.DuringSession = _ => spoke.AssistantSaid("Hello, this is an AI assistant calling for Acme. Is this Sam?");
        var paraphrased = new LoopHarness();
        paraphrased.UseRealtime();
        var paraphrasedKey = Owe(paraphrased, OutboundObligationKinds.DiscloseArtificialVoice);
        paraphrased.Realtime.DuringSession = _ => paraphrased.AssistantSaid("Hi, it's Ava from Acme. Is this Sam?");

        // Act
        await spoke.HandleAsync(VoiceAgentEventKind.Answered, cancellationToken: TestContext.Current.CancellationToken);
        await paraphrased.HandleAsync(VoiceAgentEventKind.Answered, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Hello, this is an AI assistant calling for Acme.", Assert.Single(spoke.Realtime.Sessions).OpeningNotice);
        Assert.NotEmpty(TestOutbound.Allowing.Records.Single(record => record.AttemptKey == spokeKey).DoneObligations);
        Assert.Empty(TestOutbound.Allowing.Records.Single(record => record.AttemptKey == paraphrasedKey).DoneObligations);
    }

    [Theory]
    [InlineData(AICallTransferMode.Warm)]
    [InlineData(AICallTransferMode.Cold)]
    public async Task ATransferTheRulesRefuse_LeavesTheCallerWithTheAI(AICallTransferMode mode)
    {
        // Arrange
        var harness = StartTransferHarness(mode, briefing: "Brief.", outbound: TestOutbound.Refusing(OutboundReasonCodes.DestinationNotAllowed));

        // Act
        await harness.Loop.TakeOverTurnBasedCallAsync(harness.Activity, Part<AILiveCall>(harness.Activity), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(harness.Media.SideCalls);
        Assert.Empty(harness.Media.Transfers);
        Assert.NotEmpty(harness.Media.Spoken);
        Assert.False(harness.Activity.Has<AITakeOverRequest>());
        Assert.False(harness.Activity.Has<AICallTransfer>());
        Assert.False(harness.Activity.AiEscalated);
    }

    [Fact]
    public void EveryLanguage_SaysItIsAnAI_AndForWhom()
    {
        foreach (var language in CallOpeningNotice.Languages)
        {
            // Act
            var sentence = CallOpeningNotice.GetArtificialVoice(language + "-XX", "Acme");

            // Assert
            Assert.Contains("Acme", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("{0}", CallOpeningNotice.GetArtificialVoice(language), StringComparison.Ordinal);
            Assert.NotEmpty(CallOpeningNotice.GetRecording(language));
        }

        Assert.Equal(CallOpeningNotice.GetArtificialVoice("en"), CallOpeningNotice.GetArtificialVoice("xx"));
        Assert.Equal(CallOpeningNotice.GetArtificialVoice("en"), CallOpeningNotice.GetArtificialVoice(null));
    }

    private static string Owe(LoopHarness harness, params string[] kinds)
    {
        var attemptKey = TestOutbound.Attempt("+15555550100");
        harness.Activity.Put(new OutboundCallDuties
        {
            AttemptKey = attemptKey,
            Kinds = kinds,
        });

        return attemptKey;
    }
}
