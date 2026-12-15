using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The entry point editors tidy what they were given through <see cref="ContactCenterEntryPointEditorRules"/> before
/// the entry point is validated and saved. These tests pin what the editors did before the rules moved there: only the
/// selected kind of target is kept, the ring window is stored within its limits, and only a queue line keeps a mailbox
/// of its own.
/// </summary>
public sealed class ContactCenterEntryPointEditorRulesTests
{
    /// <summary>
    /// An agent target keeps the trimmed agent and drops the queue and the AI profile.
    /// </summary>
    [Fact]
    public void ApplyTarget_ForAnAgent_KeepsOnlyTheAgent()
    {
        // Arrange
        var entryPoint = Entry(EntryPointTargetType.Agent);

        // Act
        ContactCenterEntryPointEditorRules.ApplyTarget(entryPoint);

        // Assert
        Assert.Equal(("agent-1", null, null), (entryPoint.TargetAgentId, entryPoint.TargetQueueId, entryPoint.TargetAIProfileId));
    }

    /// <summary>
    /// A queue target keeps the trimmed queue and drops the agent and the AI profile.
    /// </summary>
    [Fact]
    public void ApplyTarget_ForAQueue_KeepsOnlyTheQueue()
    {
        // Arrange
        var entryPoint = Entry(EntryPointTargetType.Queue);

        // Act
        ContactCenterEntryPointEditorRules.ApplyTarget(entryPoint);

        // Assert
        Assert.Equal((null, "queue-1", null), (entryPoint.TargetAgentId, entryPoint.TargetQueueId, entryPoint.TargetAIProfileId));
    }

    /// <summary>
    /// An AI agent target keeps the AI profile, picked on its own card, and drops the agent and the queue.
    /// </summary>
    [Fact]
    public void ApplyTarget_ForAnAIAgent_KeepsOnlyTheAIProfile()
    {
        // Arrange
        var entryPoint = Entry(EntryPointTargetType.AIAgent);

        // Act
        ContactCenterEntryPointEditorRules.ApplyTarget(entryPoint);

        // Assert
        Assert.Equal((null, null, "profile-1"), (entryPoint.TargetAgentId, entryPoint.TargetQueueId, entryPoint.TargetAIProfileId));
    }

    /// <summary>
    /// A blank target is none.
    /// </summary>
    [Fact]
    public void ApplyTarget_ABlankTarget_IsNone()
    {
        // Arrange
        var entryPoint = new ContactCenterEntryPoint { TargetType = EntryPointTargetType.Queue, TargetQueueId = "  " };

        // Act
        ContactCenterEntryPointEditorRules.ApplyTarget(entryPoint);

        // Assert
        Assert.Null(entryPoint.TargetQueueId);
    }

    /// <summary>
    /// The ring window is the default when not set, and otherwise within its limits.
    /// </summary>
    [Theory]
    [InlineData(0, ContactCenterConstants.DirectRouting.DefaultRingTimeoutSeconds)]
    [InlineData(-10, ContactCenterConstants.DirectRouting.DefaultRingTimeoutSeconds)]
    [InlineData(2, ContactCenterConstants.DirectRouting.MinimumRingTimeoutSeconds)]
    [InlineData(45, 45)]
    [InlineData(10_000, ContactCenterConstants.DirectRouting.MaximumRingTimeoutSeconds)]
    public void ApplyVoice_StoresTheRingWindowWithinItsLimits(int entered, int expected)
    {
        // Arrange
        var entryPoint = new ContactCenterEntryPoint { RingTimeoutSeconds = entered };

        // Act
        ContactCenterEntryPointEditorRules.ApplyVoice(entryPoint, EntryPointTargetType.Queue);

        // Assert
        Assert.Equal(expected, entryPoint.RingTimeoutSeconds);
    }

    /// <summary>
    /// A personal line's messages go to its agent: the shared box and the recipient picked are dropped.
    /// </summary>
    [Fact]
    public void ApplyVoice_ForAnAgentLine_SendsMessagesToTheAgentsInbox()
    {
        // Arrange
        var entryPoint = new ContactCenterEntryPoint
        {
            VoicemailDestination = EntryPointVoicemailDestination.QueueSharedBox,
            VoicemailRecipientAgentId = "agent-2",
        };

        // Act
        ContactCenterEntryPointEditorRules.ApplyVoice(entryPoint, EntryPointTargetType.Agent);

        // Assert
        Assert.Equal(EntryPointVoicemailDestination.AgentInbox, entryPoint.VoicemailDestination);
        Assert.Null(entryPoint.VoicemailRecipientAgentId);
    }

    /// <summary>
    /// A queue line delivering to the shared box has no agent recipient.
    /// </summary>
    [Fact]
    public void ApplyVoice_ForAQueueLineToTheSharedBox_DropsTheRecipient()
    {
        // Arrange
        var entryPoint = new ContactCenterEntryPoint
        {
            VoicemailDestination = EntryPointVoicemailDestination.QueueSharedBox,
            VoicemailRecipientAgentId = "agent-2",
        };

        // Act
        ContactCenterEntryPointEditorRules.ApplyVoice(entryPoint, EntryPointTargetType.Queue);

        // Assert
        Assert.Equal(EntryPointVoicemailDestination.QueueSharedBox, entryPoint.VoicemailDestination);
        Assert.Null(entryPoint.VoicemailRecipientAgentId);
    }

    /// <summary>
    /// A queue line delivering to an agent's inbox keeps the trimmed recipient.
    /// </summary>
    [Fact]
    public void ApplyVoice_ForAQueueLineToAnAgentsInbox_KeepsTheRecipient()
    {
        // Arrange
        var entryPoint = new ContactCenterEntryPoint
        {
            VoicemailDestination = EntryPointVoicemailDestination.AgentInbox,
            VoicemailRecipientAgentId = " agent-2 ",
        };

        // Act
        ContactCenterEntryPointEditorRules.ApplyVoice(entryPoint, EntryPointTargetType.Queue);

        // Assert
        Assert.Equal(EntryPointVoicemailDestination.AgentInbox, entryPoint.VoicemailDestination);
        Assert.Equal("agent-2", entryPoint.VoicemailRecipientAgentId);
    }

    private static ContactCenterEntryPoint Entry(EntryPointTargetType targetType)
        => new()
        {
            TargetType = targetType,
            TargetAgentId = " agent-1 ",
            TargetQueueId = " queue-1 ",
            TargetAIProfileId = "profile-1",
        };
}
