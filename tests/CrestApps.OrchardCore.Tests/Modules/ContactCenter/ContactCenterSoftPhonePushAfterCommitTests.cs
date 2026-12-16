using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.SignalR.Core;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Hubs;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The soft phone reads its list of calls from the telephony interaction records, so it must hear of a call only once
/// that call's record is committed. Regression: a list read between the push and the commit found no call and wiped the
/// one the phone had just shown, so an agent heard a dialer call with "Ready" on screen and nothing to hang up.
/// </summary>
public sealed class ContactCenterSoftPhonePushAfterCommitTests
{
    private static readonly ShellSettings _shellSettings = new()
    {
        Name = "TenantA",
    };

    [Fact]
    public async Task HandleAsync_InAScope_PushesTheCallOnlyAfterItsRecordIsCommitted()
    {
        // Arrange
        var setup = CreateHandler(scheduleAfterCommit: true);

        // Act
        await setup.Handler.HandleAsync(ConnectedEvent(), TestContext.Current.CancellationToken);

        // Assert: the record is written in the scope, and the phone has heard nothing yet.
        Assert.NotNull(setup.CreatedInteraction());
        setup.Client.Verify(value => value.CallStateChanged(It.IsAny<TelephonyCall>()), Times.Never);

        // The scope commits, then the push runs.
        Assert.Single(setup.ScopeExecutor.ScheduledOperations);
        await setup.ScopeExecutor.ScheduledOperation();

        setup.Client.Verify(
            value => value.CallStateChanged(It.Is<TelephonyCall>(call => call.CallId == "call-1" && call.State == CallState.Connected)),
            Times.Once);
    }

    [Fact]
    public async Task HandleAsync_OutsideAScope_PushesAtOnce()
    {
        // Arrange
        var setup = CreateHandler(scheduleAfterCommit: false);

        // Act
        await setup.Handler.HandleAsync(ConnectedEvent(), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(setup.CreatedInteraction());
        Assert.Empty(setup.ScopeExecutor.ScheduledOperations);
        setup.Client.Verify(
            value => value.CallStateChanged(It.Is<TelephonyCall>(call => call.CallId == "call-1" && call.State == CallState.Connected)),
            Times.Once);
    }

    private static InteractionEvent ConnectedEvent()
    {
        return new InteractionEvent
        {
            EventType = ContactCenterConstants.Events.CallConnected,
            InteractionId = "interaction-1",
        };
    }

    private static HandlerSetup CreateHandler(bool scheduleAfterCommit)
    {
        var interaction = new Interaction
        {
            ItemId = "interaction-1",
            ActivityItemId = "activity-1",
            ProviderName = "Telnyx",
            ProviderInteractionId = "call-1",
            CustomerAddress = "+15550001000",
            AgentId = "agent-1",
            Direction = InteractionDirection.Outbound,
            CreatedUtc = new DateTime(2026, 12, 15, 21, 0, 0, DateTimeKind.Utc),
            StartedUtc = new DateTime(2026, 12, 15, 21, 0, 5, DateTimeKind.Utc),
        }.RestorePersistedStatus(InteractionStatus.Connected);
        var session = new CallSession
        {
            ItemId = "session-1",
            InteractionId = "interaction-1",
            ProviderName = "Telnyx",
            ProviderCallId = "call-1",
            AgentId = "agent-1",
            Direction = InteractionDirection.Outbound,
            FromAddress = "+15550002000",
            ToAddress = "+15550001000",
            StartedUtc = new DateTime(2026, 12, 15, 21, 0, 5, DateTimeKind.Utc),
            AnsweredUtc = new DateTime(2026, 12, 15, 21, 0, 9, DateTimeKind.Utc),
        }.RestorePersistedState(VoiceCallState.Connected);

        var interactionManager = new Mock<IInteractionManager>();
        interactionManager.Setup(manager => manager.FindByIdAsync("interaction-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(interaction);

        var callSessionManager = new Mock<ICallSessionManager>();
        callSessionManager.Setup(manager => manager.FindByInteractionIdAsync("interaction-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var agentManager = new Mock<IAgentProfileManager>();
        agentManager.Setup(manager => manager.FindByIdAsync("agent-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentProfile
            {
                ItemId = "agent-1",
                UserId = "user-1",
                UserName = "agent.one",
            });

        TelephonyInteraction created = null;
        var store = new Mock<ITelephonyInteractionStore>();
        store.Setup(value => value.FindByCallIdAsync("user-1", "call-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((TelephonyInteraction)null);
        store.Setup(value => value.CreateAsync(It.IsAny<TelephonyInteraction>(), It.IsAny<CancellationToken>()))
            .Callback<TelephonyInteraction, CancellationToken>((telephonyInteraction, _) => created = telephonyInteraction)
            .Returns(Task.CompletedTask);

        var client = new Mock<ITelephonyClient>();
        var clients = new Mock<IHubClients<ITelephonyClient>>();
        var hubContext = new Mock<IHubContext<TelephonyHub, ITelephonyClient>>();
        clients.Setup(value => value.Group(TenantSignalRGroupName.ForUser(_shellSettings.Name, "user-1"))).Returns(client.Object);
        hubContext.SetupGet(value => value.Clients).Returns(clients.Object);

        var notifier = new SoftPhoneClientNotifier(hubContext.Object, _shellSettings);
        var services = new ServiceCollection()
            .AddSingleton<ISoftPhoneClientNotifier>(notifier)
            .BuildServiceProvider();
        var scopeExecutor = new TestContactCenterScopeExecutor(services)
        {
            ScheduleAfterCommitResult = scheduleAfterCommit,
        };

        var handler = new ContactCenterSoftPhoneEventHandler(
            interactionManager.Object,
            callSessionManager.Object,
            agentManager.Object,
            store.Object,
            notifier,
            Mock.Of<IOmnichannelActivityStore>(),
            scopeExecutor,
            NullLogger<ContactCenterSoftPhoneEventHandler>.Instance);

        return new HandlerSetup(handler, client, scopeExecutor, () => created);
    }

    private sealed record HandlerSetup(
        ContactCenterSoftPhoneEventHandler Handler,
        Mock<ITelephonyClient> Client,
        TestContactCenterScopeExecutor ScopeExecutor,
        Func<TelephonyInteraction> CreatedInteraction);
}
