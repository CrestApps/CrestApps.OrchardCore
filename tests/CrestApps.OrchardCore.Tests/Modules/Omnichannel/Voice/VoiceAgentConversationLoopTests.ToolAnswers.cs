using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Tools;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Tools;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Voice;

/// <summary>
/// What a turn-based call says when the model calls a tool before it answers. The response then holds every round: the
/// call, often with no text or with a remark such as "Let me check that", the tool's result, and the answer last.
/// </summary>
public sealed partial class VoiceAgentConversationLoopTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Let me check that.")]
    public async Task WhenTheModelLooksSomethingUp_TheCallerHearsTheAnswer(string remark)
    {
        // Arrange
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Remark = remark, Answer = "It is $42." };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "How much is it?", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, harness.Lookup.Runs);
        Assert.Equal("It is $42.", harness.Media.Spoken[^1]);
    }

    [Fact]
    public async Task WhenTheModelLooksSomethingUpAndAnswersNothing_TheCallListensAgain()
    {
        // Arrange: the remark before the call is not an answer.
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = LookupTool.ToolName, Remark = "Let me check that." };
        var spokenBefore = harness.Media.Spoken.Count;
        var listeningBefore = harness.Media.TranscriptionStarts;

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "How much is it?", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, harness.Lookup.Runs);
        Assert.Equal(spokenBefore, harness.Media.Spoken.Count);
        Assert.Equal(listeningBefore + 1, harness.Media.TranscriptionStarts);
    }

    /// <summary>
    /// The end-call tool is the one tool whose words come first: the model is told to say goodbye and then call it, so it
    /// often has nothing to add after the result. Losing that goodbye would also lose the hangup.
    /// </summary>
    [Fact]
    public async Task WhenTheGoodbyeIsSaidBesideTheEndCallTool_ItIsSpokenAndTheCallEnds()
    {
        // Arrange
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = EndCallTool.ToolName, Remark = "Thanks for your time. Goodbye." };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "No thanks, I am all set.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Thanks for your time. Goodbye.", harness.Media.Spoken[^1]);
        Assert.Equal(0, harness.Media.Hangups);

        // The closing line finishes.
        await harness.HandleAsync(VoiceAgentEventKind.SpeechEnded, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, harness.Media.Hangups);
    }

    /// <summary>
    /// The end-call tool's result asks for a goodbye, so the model often says one more after it. That one must not
    /// replace what it said before the call.
    /// </summary>
    [Theory]
    [InlineData(null, "Thank you, goodbye.", "Thank you, goodbye.")]
    [InlineData("Alright.", "Thank you, goodbye.", "Alright. Thank you, goodbye.")]
    [InlineData("We will call you on Tuesday at 3 PM. Goodbye.", "Goodbye!", "We will call you on Tuesday at 3 PM. Goodbye.")]
    [InlineData("This is Alex from Contoso Motors, we will try again soon.", "Goodbye!", "This is Alex from Contoso Motors, we will try again soon. Goodbye!")]
    [InlineData("We will try again soon.", "We will try again soon. Goodbye!", "We will try again soon. Goodbye!")]
    public async Task WhenTheModelSpeaksAfterTheEndCallTool_NothingItSaidBeforeIsLost(string remark, string answer, string expected)
    {
        // Arrange
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = EndCallTool.ToolName, Remark = remark, Answer = answer };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "No thanks, I am all set.", cancellationToken: TestContext.Current.CancellationToken);
        await harness.HandleAsync(VoiceAgentEventKind.SpeechEnded, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, harness.Media.Spoken[^1]);
        Assert.Equal(1, harness.Media.Hangups);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Goodbye!")]
    public async Task WhenTheGoodbyeIsSaidBesideAnEarlierTool_ItIsSpokenAndTheCallEnds(string answer)
    {
        // Arrange: the model says goodbye as it looks something up, and only then ends the call.
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion
        {
            FirstToolName = LookupTool.ToolName,
            FirstRemark = "We will call you on Tuesday at 3 PM. Goodbye.",
            ToolName = EndCallTool.ToolName,
            Answer = answer,
        };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "Tuesday works.", cancellationToken: TestContext.Current.CancellationToken);
        await harness.HandleAsync(VoiceAgentEventKind.SpeechEnded, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, harness.Lookup.Runs);
        Assert.Equal("We will call you on Tuesday at 3 PM. Goodbye.", harness.Media.Spoken[^1]);
        Assert.Equal(1, harness.Media.Hangups);
    }

    [Fact]
    public async Task WhenTheVoicemailMessageIsSaidBesideTheEndCallTool_ItIsTheMessageLeft()
    {
        // Arrange
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = EndCallTool.ToolName, Remark = "Hi Amani, this is Alex from Contoso Motors. We will try again soon." };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "Please leave a message after the tone.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Hi Amani, this is Alex from Contoso Motors. We will try again soon.", harness.Media.Spoken[^1]);
    }

    [Theory]
    [InlineData("One second.", "I'm connecting you with a specialist.", "I'm connecting you with a specialist.")]
    [InlineData("Te comunico con un especialista.", "", "Te comunico con un especialista.")]
    [InlineData(null, "", "Thanks. Let me connect you with a specialist who can help. Please hold for just a moment.")]
    public async Task WhenTheModelTransfersTheCall_TheCallerHearsItsOwnLineOrTheBridgeLine(string remark, string answer, string expected)
    {
        // Arrange
        var harness = await LoopHarness.AnsweredWithToolsAsync();
        harness.ToolCall = new ToolCallingCompletion { ToolName = OmnichannelHandoffHelper.TransferToAgentToolName, Remark = remark, Answer = answer };

        // Act
        await harness.HandleAsync(VoiceAgentEventKind.Transcription, "Can I speak to a person?", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(harness.RealHandoffTurn.HandoffRequested);
        Assert.Equal(expected, harness.Media.Spoken[^1]);
    }

    private sealed partial class LoopHarness
    {
        /// <summary>
        /// Gets the tool the call's profile offers, once <see cref="AnsweredWithToolsAsync"/> created the harness.
        /// </summary>
        public LookupTool Lookup { get; } = new();

        /// <summary>
        /// Gets or sets how the model answers when it calls a tool first. Without it, it answers with
        /// <see cref="Reply"/> and calls none.
        /// </summary>
        public ToolCallingCompletion ToolCall { get; set; }

        /// <summary>
        /// Gets the registry of the tools the call's profile offers; empty by default.
        /// </summary>
        public Mock<IToolRegistry> ToolRegistry { get; } = new();

        /// <summary>
        /// Creates a call that has been answered, may be handed to a person, and whose profile offers a lookup.
        /// </summary>
        public static async Task<LoopHarness> AnsweredWithToolsAsync()
        {
            var harness = new LoopHarness(useRealTurns: true);
            harness.EnableHandoff();
            harness.ToolRegistry
                .Setup(registry => registry.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([harness.Lookup.ToEntry()]);

            await harness.HandleAsync(VoiceAgentEventKind.Answered, cancellationToken: TestContext.Current.CancellationToken);

            return harness;
        }

        // The tools record on the call's own turns, as they do in its scope.
        private ServiceProvider CreateToolServices()
            => new ServiceCollection()
                .AddSingleton<IVoiceCallEndTurn>(RealEndCallTurn)
                .AddSingleton<IOmnichannelHandoffTurn>(RealHandoffTurn)
                .AddKeyedSingleton<AITool>(EndCallTool.ToolName, new EndCallTool())
                .AddKeyedSingleton<AITool>(OmnichannelHandoffHelper.TransferToAgentToolName, new TransferToAgentTool())
                .BuildServiceProvider();
    }
}
