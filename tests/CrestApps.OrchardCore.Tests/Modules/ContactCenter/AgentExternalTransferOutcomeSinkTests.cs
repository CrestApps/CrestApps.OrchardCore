using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// Somebody an agent sent on to a number outside is not left in silence when nobody answers there.
/// </summary>
public sealed class AgentExternalTransferOutcomeSinkTests
{
    private static readonly DateTime _sentUtc = new(2027, 2, 2, 17, 0, 0, DateTimeKind.Utc);

    private readonly Interaction _interaction = new() { ItemId = "interaction", ProviderInteractionId = "call" };
    private readonly Mock<IQueueTreatmentProvider> _treatment = new();

    public AgentExternalTransferOutcomeSinkTests()
    {
        InteractionTransferHistory.Open(
            _interaction,
            "agent",
            InteractionTransferTargetType.External,
            "+12125550101",
            _sentUtc,
            InteractionTransferHistory.SentToExternalNumber).CompletedUtc = _sentUtc;
    }

    [Fact]
    public async Task Handle_NobodyAnswered_TellsThePersonOnceAndEndsTheCall()
    {
        // Act
        var first = await HandleAsync(answered: false);
        var second = await HandleAsync(answered: false);

        // Assert
        Assert.True(first);
        Assert.False(second);
        var entry = Assert.Single(_interaction.TransferHistory);
        Assert.Equal(InteractionTransferHistory.ExternalNumberNotReached, entry.Result);
        Assert.Null(entry.CompletedUtc);
        VerifySpoken(Times.Once());
    }

    [Fact]
    public async Task Handle_Answered_TheEndOfThatCallSaysNothing()
    {
        // Act
        await HandleAsync(answered: true);
        await HandleAsync(answered: false);

        // Assert
        var entry = Assert.Single(_interaction.TransferHistory);
        Assert.Equal(InteractionTransferHistory.Answered, entry.Result);
        Assert.Equal(_sentUtc, entry.CompletedUtc);
        VerifySpoken(Times.Never());
    }

    [Fact]
    public async Task Handle_ThePersonHungUpFirst_SaysNothing()
    {
        // Act
        await HandleAsync(answered: false, callerLeft: true);

        // Assert
        Assert.Equal(InteractionTransferHistory.CallerHungUp, Assert.Single(_interaction.TransferHistory).Result);
        VerifySpoken(Times.Never());
    }

    [Fact]
    public async Task Handle_APhoneMenuSentThem_LeavesItAlone()
    {
        // Arrange
        Assert.Single(_interaction.TransferHistory).FromParticipantId = null;

        // Act
        var isHandled = await HandleAsync(answered: false);

        // Assert
        Assert.False(isHandled);
        VerifySpoken(Times.Never());
    }

    private void VerifySpoken(Times times)
        => _treatment.Verify(provider => provider.EndWithMessageAsync("call", It.IsAny<string>(), It.IsAny<CancellationToken>()), times);

    private Task<bool> HandleAsync(bool answered, bool callerLeft = false)
    {
        var interactions = new Mock<IInteractionManager>();
        interactions
            .Setup(manager => manager.FindByIdAsync("interaction", It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<Interaction>(_interaction));

        return new AgentExternalTransferOutcomeSink(
            interactions.Object,
            _treatment.Object,
            Mock.Of<ISession>(),
            NullLogger<AgentExternalTransferOutcomeSink>.Instance,
            new PassThroughStringLocalizer<AgentExternalTransferOutcomeSink>()).HandleAsync(
                new ExternalTransferOutcome { InteractionId = "interaction", Answered = answered, CallerLeft = callerLeft },
                TestContext.Current.CancellationToken);
    }
}
