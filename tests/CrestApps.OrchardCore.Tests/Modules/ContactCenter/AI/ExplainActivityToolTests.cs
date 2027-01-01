using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Models.Dispatch;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// Explains one activity. The case that cost a manager an afternoon: a hand-created activity with an empty channel and no
/// number of its own, whose contact does have a number.
/// </summary>
public sealed class ExplainActivityToolTests
{
    private const string CampaignId = "leadgen";
    private const string ProfileId = "profile-preview";
    private const string SupportQueueId = "q-support";

    private static readonly string _campaignQueueId = ContactCenterConstants.CampaignQueue.CreateId(CampaignId);

    [Fact]
    public async Task InvokeAsync_WhenTheChannelIsEmptyButTheContactHasANumber_SaysItIsDialableAndChangesNothing()
    {
        // Arrange
        var activity = NewActivity();
        var host = HostFor(activity, eligibility: context =>
        {
            // What the dialer's own gate does: it takes the contact's current number when the record has none.
            context.Activity.PreferredDestination = "+17025550123";

            return DialerEligibilityResult.Eligible();
        });

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.Contains("DestinationFromContact", ContactCenterToolHost.FindingCodes(result));
        Assert.Contains("can be dialed or offered now", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Equal("(empty)", result.GetProperty("activity").GetProperty("channel").GetString());
        Assert.False(result.GetProperty("activity").GetProperty("hasOwnNumber").GetBoolean());
        Assert.Null(activity.PreferredDestination);
        Assert.Contains("0123", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("7025550123", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheChannelIsEmptyAndTheContactHasNoNumber_SaysTheDialerFailsItForGood()
    {
        // Arrange
        var activity = NewActivity();
        var host = HostFor(activity, eligibility: _ => DialerEligibilityResult.Suppressed(DialerSuppressionReason.NoDestination, "The activity has no destination to dial."));

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        var finding = result.GetProperty("findings")[0];
        Assert.Equal("Suppressed.NoDestination", finding.GetProperty("code").GetString());
        Assert.Equal("certain", finding.GetProperty("likelihood").GetString());
        Assert.Contains("channel is empty and its contact has no phone number", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("fails such a record for good", finding.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("is not being dialed", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheActivityIsAlreadyFailed_SaysItIsClosedAndNeverRetried()
    {
        // Arrange
        var activity = NewActivity();
        activity.Status = ActivityStatus.Failed;
        activity.TerminalReasonCode = "no-destination";
        var host = HostFor(activity);

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.Equal("NotPending", result.GetProperty("findings")[0].GetProperty("code").GetString());
        Assert.Contains("no-destination", result.GetProperty("findings")[0].GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenThePendingActivityIsAssignedToAUserAndInNoQueue_SaysItIsOnTheirOwnList()
    {
        // Arrange
        var activity = NewActivity();
        activity.AssignedToId = "user-5";
        activity.AssignedToUsername = "maria";
        var host = HostFor(activity, queueItem: null, blocker: DispatchBlocker.AssignedToUser);

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.Equal("AssignedToUser", result.GetProperty("findings")[0].GetProperty("code").GetString());
        Assert.Contains("maria", result.GetProperty("findings")[0].GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRule_WhenTheCampaignIsNotOverseen_RefusesAsForAnActivityThatDoesNotExist()
    {
        // Arrange
        var activity = NewActivity();
        var host = HostFor(activity);
        host.DoesNotOversee(_campaignQueueId);

        // Act
        var notOverseen = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", activity.ItemId));
        var missing = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", "missing"));

        // Assert
        Assert.False(notOverseen.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Contains("missing", missing.Reason, StringComparison.Ordinal);
        Assert.Equal(missing.Reason.Replace("missing", activity.ItemId, StringComparison.Ordinal), notOverseen.Reason);
    }

    [Fact]
    public async Task TheRule_WhenTheCallNamesNoActivity_AsksForOne()
    {
        // Act
        var decision = await HostFor(NewActivity()).DecideAsync(ExplainActivityTool.ToolName);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("which activity", decision.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRule_WhenAnActivityOutsideACampaignIsInAQueueThatIsNotOverseen_Refuses(bool queueFromReservation)
    {
        // Arrange: an inbound call belongs to no campaign. Its queue is the one its queue item or its reservation names.
        var activity = NewActivity();
        activity.CampaignId = null;
        var host = queueFromReservation
            ? HostFor(activity, blocker: DispatchBlocker.AssignedToUser, reservations: [SupportReservation(activity)])
            : HostFor(activity, queueItem: SupportQueueItem(activity));
        host.DoesNotOversee(SupportQueueId);

        // Act
        var decision = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", activity.ItemId));

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task InvokeAsync_WhenAnActivityOutsideACampaignIsInAQueueThatIsOverseen_ExplainsIt()
    {
        // Arrange
        var activity = NewActivity();
        activity.CampaignId = null;
        var host = HostFor(activity, queueItem: SupportQueueItem(activity));

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.False(result.TryGetProperty("error", out _));
        Assert.Equal(SupportQueueId, result.GetProperty("queueItem").GetProperty("queueId").GetString());
        Assert.DoesNotContain("Utc", result.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task TheRule_WhenTheActivityIsInNoQueueAtAll_AllowsOnlyWhoOverseesAQueueItsAgentIsSignedInTo(
        bool assignedToTheAgent,
        bool overseesTheAgentsQueue,
        bool explained)
    {
        // Arrange: no campaign, no queue item, no reservation and no call. The live dashboard shows such work, like an
        // agent's own phone call, to whoever oversees a queue its agent is signed in to, and to nobody when it has no agent.
        var agent = ContactCenterToolHost.Agent("a1", "maria", AgentPresenceStatus.Available, SupportQueueId);
        var activity = NewActivity();
        activity.CampaignId = null;
        activity.AssignedToId = assignedToTheAgent ? agent.UserId : null;
        var host = HostFor(activity, blocker: DispatchBlocker.AssignedToUser, agents: [agent]);

        if (!overseesTheAgentsQueue)
        {
            host.DoesNotOversee(SupportQueueId);
        }

        // Act
        var decision = await host.DecideAsync(ExplainActivityTool.ToolName, ("activityId", activity.ItemId));

        // Assert
        Assert.Equal(explained, decision.IsAllowed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvokeAsync_WhenACampaignCallWaitsInAnotherQueue_NamesItsCampaignAndProfileOnlyToWhoOverseesTheCampaign(bool overseesTheCampaign)
    {
        // Arrange: a call of a campaign was handed over to the support queue, which this person oversees.
        var activity = NewActivity();
        var host = HostFor(activity, queueItem: SupportQueueItem(activity));

        if (!overseesTheCampaign)
        {
            host.DoesNotOversee(_campaignQueueId);
        }

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.Equal(overseesTheCampaign, result.ToString().Contains("Lead Generation", StringComparison.Ordinal));
        Assert.Equal(overseesTheCampaign, result.TryGetProperty("dialerProfile", out _));
        Assert.Equal(overseesTheCampaign, result.ToString().Contains("Preview dialing", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(QueueItemStatus.Completed)]
    [InlineData(QueueItemStatus.Removed)]
    public async Task InvokeAsync_WhenItsQueueItemIsFinished_SaysItIsInNoQueue(QueueItemStatus status)
    {
        // Arrange: the queue item is kept after the record was taken off the dialer.
        var activity = NewActivity();
        var host = HostFor(activity, queueItem: new QueueItem { ItemId = "qi-old", QueueId = _campaignQueueId, ActivityItemId = activity.ItemId }.RestorePersistedStatus(status));

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.Contains("NotInQueue", ContactCenterToolHost.FindingCodes(result));
        Assert.False(result.TryGetProperty("queueItem", out _));
        Assert.DoesNotContain("can be dialed or offered now", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DispatchBlocker.QueueDisabled)]
    [InlineData(DispatchBlocker.BusinessHoursClosed)]
    public async Task InvokeAsync_WhenItWaitsInAQueueThatHandsNobodyWork_SaysThatIsWhy(DispatchBlocker blocker)
    {
        // Arrange: an inbound call waits in a stored queue that is off or closed.
        var activity = NewActivity();
        activity.CampaignId = null;
        var host = HostFor(activity, queueItem: SupportQueueItem(activity), queueBlocker: blocker);

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        var finding = Assert.Single(result.GetProperty("findings").EnumerateArray(), entry => entry.GetProperty("code").GetString() == $"Queue.{blocker}");
        Assert.Equal("certain", finding.GetProperty("likelihood").GetString());
        Assert.DoesNotContain("can be dialed or offered now", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, "one of its next runs")]
    [InlineData(5, "at 2026-11-06 18:00:00")]
    public async Task InvokeAsync_WhenTheAIWorksIt_SaysWhenItStartsInsteadOfThatItIsInNoQueue(int hoursFromNow, string says)
    {
        // Arrange
        var activity = NewActivity();
        activity.InteractionType = ActivityInteractionType.Automated;
        activity.Channel = "Phone";
        activity.PreferredDestination = "+17025550123";
        activity.ScheduledUtc = ContactCenterToolHost.Now.AddHours(hoursFromNow);
        var host = HostFor(activity, inNoQueue: true);

        // Act
        var result = await host.RunAsync(new ExplainActivityTool(), ("activityId", activity.ItemId));

        // Assert
        Assert.DoesNotContain("NotInQueue", ContactCenterToolHost.FindingCodes(result));
        Assert.Contains("worked by the AI", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains(says, result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    private static QueueItem SupportQueueItem(OmnichannelActivity activity)
        => new QueueItem
        {
            ItemId = "qi-2",
            QueueId = SupportQueueId,
            ActivityItemId = activity.ItemId,
            EnqueuedUtc = ContactCenterToolHost.Now.AddMinutes(-5),
        }.RestorePersistedStatus(QueueItemStatus.Waiting);

    private static ActivityReservation SupportReservation(OmnichannelActivity activity)
        => new()
        {
            ItemId = "res-2",
            ActivityItemId = activity.ItemId,
            QueueId = SupportQueueId,
            AgentId = "a1",
            CreatedUtc = ContactCenterToolHost.Now.AddSeconds(-10),
            ExpiresUtc = ContactCenterToolHost.Now.AddSeconds(20),
        };

    private static OmnichannelActivity NewActivity()
        => new()
        {
            ItemId = "act-e",
            Status = ActivityStatus.Pending,
            Channel = string.Empty,
            PreferredDestination = null,
            CampaignId = CampaignId,
            DialerProfileId = ProfileId,
            InteractionType = ActivityInteractionType.Manual,
            ScheduledUtc = ContactCenterToolHost.Now.AddDays(-1),
            CreatedUtc = ContactCenterToolHost.Now.AddDays(-1),
        };

    private static ContactCenterToolHost HostFor(
        OmnichannelActivity activity,
        Func<DialerEligibilityContext, DialerEligibilityResult> eligibility = null,
        QueueItem queueItem = null,
        DispatchBlocker blocker = DispatchBlocker.DialableNow,
        ActivityReservation[] reservations = null,
        AgentProfile[] agents = null,
        DispatchBlocker? queueBlocker = null,
        bool inNoQueue = false)
    {
        queueItem ??= new QueueItem
        {
            ItemId = "qi-1",
            QueueId = _campaignQueueId,
            ActivityItemId = activity.ItemId,
            DialerProfileId = ProfileId,
            EnqueuedUtc = ContactCenterToolHost.Now.AddHours(-1),
        }.RestorePersistedStatus(QueueItemStatus.Waiting);

        if (inNoQueue || blocker == DispatchBlocker.AssignedToUser)
        {
            queueItem = null;
        }

        var host = new ContactCenterToolHost()
            .WithQueues()
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents(agents ?? [])
            .WithDecisionLog();
        var profile = new DialerProfile { ItemId = ProfileId, Name = "Preview dialing", Mode = DialerMode.Preview, Enabled = true };

        var activities = new Mock<IOmnichannelActivityManager>();
        activities
            .Setup(manager => manager.FindByIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activity);
        activities
            .Setup(manager => manager.FindByIdAsync(It.Is<string>(id => id != activity.ItemId), It.IsAny<CancellationToken>()))
            .ReturnsAsync((OmnichannelActivity)null);

        var items = new Mock<IQueueItemManager>();
        items
            .Setup(manager => manager.FindByActivityIdAsync(activity.ItemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(queueItem);

        var reservationManager = new Mock<IActivityReservationManager>();
        reservationManager
            .Setup(manager => manager.GetActiveByActivityAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservations ?? []);

        var interactions = new Mock<IInteractionManager>();
        interactions
            .Setup(manager => manager.FindByActivityIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Interaction)null);

        var diagnostics = new Mock<IDialerDispatchDiagnosticsService>();
        diagnostics
            .Setup(service => service.DiagnoseAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> ids, CancellationToken _) => (IReadOnlyList<QueueDispatchDiagnostics>)[.. ids.Select(id => new QueueDispatchDiagnostics { QueueId = id, QueueBlocker = queueBlocker })]);

        host.Services.AddSingleton(diagnostics.Object);
        host.Services.AddSingleton(activities.Object);
        host.Services.AddSingleton(items.Object);
        host.Services.AddSingleton(reservationManager.Object);
        host.Services.AddSingleton(interactions.Object);
        host.Services.AddSingleton<DialerRecordClassifier>(new FakeClassifier(profile, blocker));

        if (eligibility is not null)
        {
            var service = new Mock<IDialerEligibilityService>();
            service
                .Setup(value => value.EvaluateAsync(It.IsAny<DialerEligibilityContext>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DialerEligibilityContext context, CancellationToken _) => eligibility(context));
            host.Services.AddSingleton(service.Object);
        }

        return host;
    }

    private sealed class FakeClassifier : DialerRecordClassifier
    {
        private readonly DialerProfile _profile;
        private readonly DispatchBlocker _blocker;

        public FakeClassifier(DialerProfile profile, DispatchBlocker blocker)
            : base(null, null, null, null, null)
        {
            _profile = profile;
            _blocker = blocker;
        }

        public override Task<DialerProfile> ReadProfileAsync(string profileId, CancellationToken cancellationToken)
            => Task.FromResult(_profile);

        public override Task<IReadOnlyDictionary<string, DialerRecordVerdict>> ClassifyAsync(
            IReadOnlyCollection<DialerRecordInput> records,
            DateTime now,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<string, DialerRecordVerdict>>(
                records.ToDictionary(record => record.ActivityId, _ => new DialerRecordVerdict(_blocker, null, null), StringComparer.Ordinal));
    }
}
