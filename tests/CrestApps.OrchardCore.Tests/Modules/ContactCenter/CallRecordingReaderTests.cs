using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The call recordings page finds, audits, transcribes and erases recordings through <see cref="CallRecordingReader"/>.
/// These tests pin what the page did before the code moved there: a recording the viewer may not hear, or that can't
/// play, is not found; opening one goes on its interaction's trail as the right actor; and an erasure goes through
/// recording governance, refuses a recording under legal hold, falls back to deleting the media, and marks only the
/// erased recording, saving nothing when it fails.
/// </summary>
public sealed class CallRecordingReaderTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    private static readonly CallRecordingAccess _supervisor = new("supervisor-1", CanListOwn: true, CanListEveryone: true);
    private static readonly CallRecordingAccess _agent = new("agent-1", CanListOwn: true, CanListEveryone: false);

    private readonly Mock<ICallRecordingStore> _store = new();
    private readonly Mock<IRecordingAccessGovernanceService> _governance = new();
    private readonly Mock<IInteractionManager> _interactions = new();
    private readonly Mock<IRecordingMediaStore> _media = new();
    private readonly List<CallRecording> _recordings = [];

    public CallRecordingReaderTests()
    {
        _store.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_recordings.FirstOrDefault(recording => recording.ItemId == id)));
    }

    /// <summary>
    /// A blank id finds nothing, without reading the store.
    /// </summary>
    [Fact]
    public async Task FindPlayableAsync_ForABlankId_FindsNothing()
    {
        // Act
        var recording = await Reader().FindPlayableAsync(" ", _supervisor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(recording);
        _store.Verify(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A recording that never landed, was erased, or has no media is not found.
    /// </summary>
    [Theory]
    [InlineData(false, false, "media-1")]
    [InlineData(true, true, "media-1")]
    [InlineData(true, false, null)]
    public async Task FindPlayableAsync_ForARecordingThatCannotPlay_FindsNothing(bool stored, bool erased, string storageReference)
    {
        // Arrange
        _recordings.Add(new CallRecording
        {
            ItemId = "recording-1",
            AgentUserId = "agent-1",
            StoredUtc = stored ? _now : null,
            ErasedUtc = erased ? _now : null,
            StorageReference = storageReference,
        });

        // Act
        var recording = await Reader().FindPlayableAsync("recording-1", _supervisor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(recording);
    }

    /// <summary>
    /// An agent who may only hear their own calls finds their own recording, not a colleague's; a supervisor finds both.
    /// </summary>
    [Fact]
    public async Task FindPlayableAsync_FindsOnlyTheRecordingsTheViewerMayHear()
    {
        // Arrange
        _recordings.Add(Playable("own", "agent-1"));
        _recordings.Add(Playable("colleague", "agent-2"));
        var reader = Reader();

        // Act and Assert
        Assert.NotNull(await reader.FindPlayableAsync("own", _agent, TestContext.Current.CancellationToken));
        Assert.Null(await reader.FindPlayableAsync("colleague", _agent, TestContext.Current.CancellationToken));
        Assert.NotNull(await reader.FindPlayableAsync("colleague", _supervisor, TestContext.Current.CancellationToken));
        Assert.Null(await reader.FindPlayableAsync("own", CallRecordingAccess.None, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A supervisor opening a colleague's recording goes on the interaction's trail as a supervisor, and an agent opening
    /// their own as an agent.
    /// </summary>
    [Fact]
    public async Task AuditAccessAsync_RecordsTheOpeningOnTheInteractionsTrail_AsTheRightActor()
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1", interactionId: "interaction-1");
        _governance.Setup(service => service.RecordAccessAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var reader = Reader();

        // Act
        await reader.AuditAccessAsync(recording, _supervisor, "playback", TestContext.Current.CancellationToken);
        await reader.AuditAccessAsync(recording, _agent, "download", TestContext.Current.CancellationToken);

        // Assert
        _governance.Verify(service => service.RecordAccessAsync("interaction-1", ContactCenterActor.Supervisor("supervisor-1"), "playback", It.IsAny<CancellationToken>()), Times.Once);
        _governance.Verify(service => service.RecordAccessAsync("interaction-1", ContactCenterActor.Agent("agent-1"), "download", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A recording of no interaction has no trail to join, so the opening is only logged.
    /// </summary>
    [Fact]
    public async Task AuditAccessAsync_ForARecordingOfNoInteraction_DoesNotUseTheTrail()
    {
        // Act
        await Reader().AuditAccessAsync(Playable("recording-1", "agent-1"), _supervisor, "playback", TestContext.Current.CancellationToken);

        // Assert
        _governance.Verify(service => service.RecordAccessAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// The transcript comes from the first source that has one; a source that fails or has no phrases is passed over.
    /// </summary>
    [Fact]
    public async Task GetTranscriptAsync_TakesTheFirstSourceWithPhrases()
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1");
        var failing = new Mock<ICallRecordingTranscriptProvider>();
        failing.Setup(provider => provider.GetTranscriptAsync(recording, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("down"));
        var empty = new Mock<ICallRecordingTranscriptProvider>();
        empty.Setup(provider => provider.GetTranscriptAsync(recording, It.IsAny<CancellationToken>())).ReturnsAsync(new CallRecordingTranscript());
        var transcript = new CallRecordingTranscript { Phrases = [new CallRecordingTranscriptPhrase()] };
        var working = new Mock<ICallRecordingTranscriptProvider>();
        working.Setup(provider => provider.GetTranscriptAsync(recording, It.IsAny<CancellationToken>())).ReturnsAsync(transcript);

        // Act
        var found = await Reader([failing.Object, empty.Object, working.Object]).GetTranscriptAsync(recording, TestContext.Current.CancellationToken);
        var none = await Reader([failing.Object, empty.Object]).GetTranscriptAsync(recording, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(transcript, found);
        Assert.Null(none);
    }

    /// <summary>
    /// An interaction's recording that governance erases is marked erased at once and saved; its media is left to the
    /// erasure.
    /// </summary>
    [Fact]
    public async Task EraseAsync_WhenGovernanceErasesTheInteractionsRecording_MarksItErased()
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1", interactionId: "interaction-1");
        _governance.Setup(service => service.EraseAsync("interaction-1", ContactCenterActor.Supervisor("supervisor-1"), "Customer asked", It.IsAny<CancellationToken>()))
            .ReturnsAsync(RecordingErasureDecision.Erase());

        // Act
        var outcome = await Reader().EraseAsync(recording, _supervisor, "Customer asked");

        // Assert
        Assert.Equal(CallRecordingErasureOutcome.Erased, outcome);
        Assert.Equal(_now, recording.ErasedUtc);
        _store.Verify(store => store.UpdateAsync(recording, It.IsAny<CancellationToken>()), Times.Once);
        _media.Verify(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A recording under legal hold, whether governance says so or the interaction holds it, is not erased.
    /// </summary>
    [Theory]
    [InlineData(ContactCenterConstants.RecordingErasureDenyReason.LegalHold, false)]
    [InlineData(ContactCenterConstants.RecordingErasureDenyReason.NoRecording, true)]
    public async Task EraseAsync_ForARecordingUnderLegalHold_ErasesNothing(string denyReason, bool interactionHold)
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1", interactionId: "interaction-1");
        _governance.Setup(service => service.EraseAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(RecordingErasureDecision.Deny(denyReason));
        _interactions.Setup(manager => manager.FindByIdAsync("interaction-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new Interaction { ItemId = "interaction-1", RecordingLegalHold = interactionHold }));
        _media.Setup(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var outcome = await Reader().EraseAsync(recording, _supervisor, "Customer asked");

        // Assert
        Assert.Equal(CallRecordingErasureOutcome.LegalHold, outcome);
        Assert.Null(recording.ErasedUtc);
        _store.Verify(store => store.UpdateAsync(It.IsAny<CallRecording>(), It.IsAny<CancellationToken>()), Times.Never);
        _media.Verify(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// When the interaction no longer names the recording and holds nothing, the recording's own media is deleted and
    /// the recording is marked erased.
    /// </summary>
    [Fact]
    public async Task EraseAsync_WhenTheInteractionNoLongerNamesTheRecording_DeletesItsMedia()
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1", interactionId: "interaction-1");
        _governance.Setup(service => service.EraseAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(RecordingErasureDecision.Deny(ContactCenterConstants.RecordingErasureDenyReason.NoRecording));
        _interactions.Setup(manager => manager.FindByIdAsync("interaction-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new Interaction { ItemId = "interaction-1" }));
        _media.Setup(store => store.DeleteAsync("media-recording-1", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var outcome = await Reader().EraseAsync(recording, _supervisor, "Customer asked");

        // Assert
        Assert.Equal(CallRecordingErasureOutcome.Erased, outcome);
        Assert.Equal(_now, recording.ErasedUtc);
        _media.Verify(store => store.DeleteAsync("media-recording-1", It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(store => store.UpdateAsync(recording, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A recording of no interaction is erased by deleting its own media, without governance.
    /// </summary>
    [Fact]
    public async Task EraseAsync_ForARecordingOfNoInteraction_DeletesItsMedia()
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1");
        _media.Setup(store => store.DeleteAsync("media-recording-1", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var outcome = await Reader().EraseAsync(recording, _supervisor, "Customer asked");

        // Assert
        Assert.Equal(CallRecordingErasureOutcome.Erased, outcome);
        Assert.Equal(_now, recording.ErasedUtc);
        _governance.Verify(service => service.EraseAsync(It.IsAny<string>(), It.IsAny<ContactCenterActor>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _store.Verify(store => store.UpdateAsync(recording, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Media that can't be deleted, or no media store, erases nothing and saves nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EraseAsync_WhenTheMediaCannotBeDeleted_ErasesNothing(bool hasMediaStore)
    {
        // Arrange
        var recording = Playable("recording-1", "agent-1");
        _media.Setup(store => store.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var reader = hasMediaStore ? Reader() : Reader(mediaStores: []);

        // Act
        var outcome = await reader.EraseAsync(recording, _supervisor, "Customer asked");

        // Assert
        Assert.Equal(CallRecordingErasureOutcome.Failed, outcome);
        Assert.Null(recording.ErasedUtc);
        _store.Verify(store => store.UpdateAsync(It.IsAny<CallRecording>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private CallRecordingReader Reader(IEnumerable<ICallRecordingTranscriptProvider> transcriptProviders = null, IEnumerable<IRecordingMediaStore> mediaStores = null)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        return new CallRecordingReader(
            _store.Object,
            _governance.Object,
            transcriptProviders ?? [],
            _interactions.Object,
            mediaStores ?? [_media.Object],
            clock.Object,
            NullLogger<CallRecordingReader>.Instance);
    }

    private static CallRecording Playable(string id, string agentUserId, string interactionId = null)
        => new()
        {
            ItemId = id,
            AgentUserId = agentUserId,
            InteractionId = interactionId,
            StoredUtc = _now.AddDays(-1),
            StorageReference = "media-" + id,
        };
}
