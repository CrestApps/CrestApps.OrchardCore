using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Models.Dispatch;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// The dispatch diagnostics, stuck work, configuration and roster tools.
/// </summary>
public sealed class QueueHealthToolsTests
{
    private const string CampaignId = "leadgen";
    private const string QueueId = "q-preview";

    private static readonly string _campaignQueueId = ContactCenterConstants.CampaignQueue.CreateId(CampaignId);

    [Fact]
    public async Task DispatchDiagnostics_WhenACampaignHasDialableWorkAndNobodyIsSignedIn_ListsItAsQuiet()
    {
        // Arrange
        var host = DispatchHost(Diagnosis(dialable: 5, waiting: 5), []);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool());

        // Assert
        Assert.Equal("Lead Generation", result.GetProperty("quietQueues").GetProperty("items")[0].GetString());
        Assert.Contains("work due but nothing happening", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("NobodySignedIn", ContactCenterToolHost.FindingCodes(result.GetProperty("queues").GetProperty("items")[0]));
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenAgentsAreAvailableButRoutingNeverDecided_SaysRoutingMayNotBeRunning()
    {
        // Arrange
        var agent = ContactCenterToolHost.Agent("a1", "agent1", AgentPresenceStatus.Available);
        agent.CampaignIds = [CampaignId];
        var host = DispatchHost(Diagnosis(dialable: 5, waiting: 5), [agent]);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool());

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Contains("Routing.Quiet", ContactCenterToolHost.FindingCodes(queue));
        Assert.Contains("never recorded a decision", queue.GetProperty("findings").EnumerateArray().First(finding => finding.GetProperty("code").GetString() == "Routing.Quiet").GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenTheQueueIsTurnedOff_SaysThat()
    {
        // Arrange
        var diagnosis = Diagnosis(dialable: 0, waiting: 4);
        diagnosis.QueueBlocker = DispatchBlocker.QueueDisabled;
        var host = DispatchHost(diagnosis, []);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool());

        // Assert
        Assert.Contains("Queue.QueueDisabled", ContactCenterToolHost.FindingCodes(result.GetProperty("queues").GetProperty("items")[0]));
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenNothingIsPending_SaysThereIsNoWorkInsteadOfListingQueues()
    {
        // Arrange
        var host = DispatchHost(Diagnosis(dialable: 0, waiting: 0, pending: 0), []);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool());

        // Assert
        Assert.Equal(0, result.GetProperty("queuesWithWork").GetInt32());
        Assert.Contains("no work for routing", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenOneQueueIsNotOverseen_NeitherDiagnosesNorNamesIt()
    {
        // Arrange
        var host = DispatchHost(Diagnosis(dialable: 5, waiting: 5), [], new ActivityQueue { ItemId = "q-payroll", Name = "Payroll", Enabled = true })
            .DoesNotOversee("q-payroll");

        // Act
        var all = await host.RunAsync(new DispatchDiagnosticsTool(), ("includeHealthy", "true"));
        var notOverseen = await host.RunAsync(new DispatchDiagnosticsTool(), ("campaignOrQueue", "Pay"));
        var missing = await host.RunAsync(new DispatchDiagnosticsTool(), ("campaignOrQueue", "zzz"));

        // Assert
        Assert.Equal(1, all.GetProperty("queuesWithWork").GetInt32());
        Assert.DoesNotContain("Payroll", all.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("q-payroll", all.ToString(), StringComparison.Ordinal);
        Assert.Equal(missing.GetProperty("error").GetString().Replace("zzz", "Pay", StringComparison.Ordinal), notOverseen.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData(AgentPresenceStatus.Reserved)]
    [InlineData(AgentPresenceStatus.Busy)]
    [InlineData(AgentPresenceStatus.WrapUp)]
    public async Task DispatchDiagnostics_WhenEveryAgentIsAtWork_DoesNotCallTheQueueAProblem(AgentPresenceStatus presence)
    {
        // Arrange: the only agent holds an offer or is on a call, so routing says nobody is available for the rest.
        var agent = ContactCenterToolHost.Agent("a1", "agent1", presence);
        agent.CampaignIds = [CampaignId];
        var diagnosis = Diagnosis(dialable: 4, waiting: 4);
        diagnosis.RoutingFinding = new DispatchRoutingFinding { OccurredUtc = ContactCenterToolHost.Now.AddMinutes(-1), Reason = ActivityRoutingReasons.NoAgentsAvailable };
        var host = DispatchHost(diagnosis, [agent]);
        var decisionLog = new Mock<IDialerDecisionLog>();
        decisionLog
            .Setup(log => log.GetLastRoutingDecisionTimesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, DateTime> { [_campaignQueueId] = ContactCenterToolHost.Now.AddMinutes(-1) });
        host.Services.AddSingleton(decisionLog.Object);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool(), ("includeHealthy", "true"));

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal(0, result.GetProperty("quietQueues").GetProperty("total").GetInt32());
        Assert.Contains("working for all of them", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Equal(["AgentsBusy", "Routing.LastDecision"], ContactCenterToolHost.FindingCodes(queue));
        Assert.All(queue.GetProperty("findings").EnumerateArray(), finding => Assert.Equal("informational", finding.GetProperty("likelihood").GetString()));
        Assert.Contains("is working", queue.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Equal("2026-11-06T12:59:00-05:00", queue.GetProperty("lastRoutingDecision").GetString());
    }

    [Theory]
    [InlineData(AgentPresenceStatus.Break)]
    [InlineData(AgentPresenceStatus.Away)]
    public async Task DispatchDiagnostics_WhenEveryAgentIsAway_StillCallsTheQueueQuiet(AgentPresenceStatus presence)
    {
        // Arrange
        var agent = ContactCenterToolHost.Agent("a1", "agent1", presence);
        agent.CampaignIds = [CampaignId];
        var host = DispatchHost(Diagnosis(dialable: 4, waiting: 4), [agent]);

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool());

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal(1, result.GetProperty("quietQueues").GetProperty("total").GetInt32());
        Assert.Contains("NoAvailableAgent", ContactCenterToolHost.FindingCodes(queue));
        Assert.False(queue.TryGetProperty("lastRoutingDecision", out _));
    }

    [Fact]
    public void Quiet_IsOnlyTrueWhenWorkIsDueAndSomethingSpecificExplainsWhyNothingHappens()
    {
        // Arrange
        var facts = new QueueDispatchFacts(Diagnosis(dialable: 3, waiting: 3), "Lead Generation", ContactCenterToolHost.Now.AddMinutes(-3), 2, 2, 0, null, null, null, ContactCenterToolHost.Now);

        // Act
        var recent = DispatchAnalyzer.Analyze(facts, ContactCenterToolHost.Times);
        var stale = DispatchAnalyzer.Analyze(facts with { LastRoutingDecisionUtc = ContactCenterToolHost.Now.AddMinutes(-30) }, ContactCenterToolHost.Times);

        // Assert
        Assert.False(DispatchAnalyzer.IsQuiet(recent));
        Assert.True(DispatchAnalyzer.IsQuiet(stale));
    }

    [Fact]
    public async Task StuckWork_WhenAnExpiredReservationStillHoldsAWaitingItem_SaysItBlocksTheQueue()
    {
        // Arrange
        var reservation = new ActivityReservation
        {
            ItemId = "res-1",
            ActivityItemId = "act-1",
            QueueId = QueueId,
            AgentId = "agent-1",
            CreatedUtc = ContactCenterToolHost.Now.AddMinutes(-30),
            ExpiresUtc = ContactCenterToolHost.Now.AddMinutes(-20),
        };
        var host = StuckHost(
            expired: [reservation],
            itemStatus: QueueItemStatus.Waiting,
            orphans: [new OrphanedActivity("act-8", CampaignId, "Dialing", ContactCenterToolHost.Now.AddHours(-1), WouldRequeue: true), new OrphanedActivity("act-9", CampaignId, "InProgress", null, WouldRequeue: false)]);

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        var codes = ContactCenterToolHost.FindingCodes(result);
        Assert.Contains("ReservationBlocksWaitingItem", codes);
        Assert.Contains("OrphanedActivities", codes);
        Assert.StartsWith("Found stuck work", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Equal("act-1", result.GetProperty("expiredReservations").GetProperty("items")[0].GetProperty("activityId").GetString());
        Assert.Equal(2, result.GetProperty("orphanedActivities").GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task StuckWork_WhenAnExpiredReservationIsInNoQueue_ListsItOnlyToWhoOverseesAQueueItsAgentIsSignedInTo(
        bool agentIsKnown,
        bool overseesTheAgentsQueue,
        bool listed)
    {
        // Arrange: a call offered straight to an agent has no queue. The live dashboard shows such work, like an agent's
        // own phone call, to whoever oversees a queue its agent is signed in to, and to nobody when it has no agent.
        var reservation = new ActivityReservation
        {
            ItemId = "res-2",
            ActivityItemId = "act-2",
            AgentId = "agent-1",
            CreatedUtc = ContactCenterToolHost.Now.AddMinutes(-30),
            ExpiresUtc = ContactCenterToolHost.Now.AddMinutes(-20),
        };
        var agent = ContactCenterToolHost.Agent("agent-1", "maria", AgentPresenceStatus.Reserved, QueueId);
        var host = StuckHost(expired: [reservation], itemStatus: null, orphans: [], agents: agentIsKnown ? [agent] : []);

        if (!overseesTheAgentsQueue)
        {
            host.DoesNotOversee(QueueId);
        }

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        Assert.Equal(listed ? 1 : 0, result.GetProperty("expiredReservations").GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public async Task StuckWork_WhenAnOrphanedActivityIsOutsideACampaign_ListsItOnlyToWhoOverseesItsQueue(
        bool inAQueue,
        bool hasACall,
        bool overseesTheQueue,
        bool listed)
    {
        // Arrange: an inbound call belongs to no campaign. Its queue is its queue item's, or its call's once the queue item
        // is gone, and without either it is in no queue.
        var host = StuckHost(
            expired: [],
            itemStatus: inAQueue ? QueueItemStatus.Assigned : null,
            orphans: [new OrphanedActivity("act-7", null, "InProgress", null, WouldRequeue: false)],
            callQueueId: hasACall ? QueueId : null);

        if (!overseesTheQueue)
        {
            host.DoesNotOversee(QueueId);
        }

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        Assert.Equal(listed ? 1 : 0, result.GetProperty("orphanedActivities").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task StuckWork_WhenTheFirstPageIsAllOfAnotherQueue_ReadsOnAndFindsTheirs()
    {
        // Arrange: the oldest expired reservations are of a queue this person does not oversee; theirs is on the next page.
        ActivityReservation Expired(string id, string queueId) => new()
        {
            ItemId = id,
            ActivityItemId = "act-" + id,
            QueueId = queueId,
            CreatedUtc = ContactCenterToolHost.Now.AddMinutes(-30),
            ExpiresUtc = ContactCenterToolHost.Now.AddMinutes(-20),
        };

        var host = StuckHost(expired: [], itemStatus: null, orphans: []).DoesNotOversee("q-other");
        var next = ContactCenterToolHost.Now.AddMinutes(-25);
        var reservations = new Mock<IActivityReservationManager>();
        reservations
            .Setup(manager => manager.GetExpiredAsync(It.IsAny<DateTime>(), null, It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpiredReservationPage([Expired("other", "q-other")], next, 7));
        reservations
            .Setup(manager => manager.GetExpiredAsync(It.IsAny<DateTime>(), next, 7, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpiredReservationPage([Expired("mine", QueueId)], null, 0));
        host.Services.AddSingleton(reservations.Object);

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        Assert.Equal("mine", Assert.Single(result.GetProperty("expiredReservations").GetProperty("items").EnumerateArray()).GetProperty("reservationId").GetString());
        Assert.DoesNotContain("other", result.ToString(), StringComparison.Ordinal);
        Assert.False(result.TryGetProperty("readLimit", out _));
    }

    [Fact]
    public async Task StuckWork_WhenNothingIsStuck_SaysSo()
    {
        // Arrange
        var host = StuckHost(expired: [], itemStatus: null, orphans: []);

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        Assert.StartsWith("Nothing is stuck", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Empty(result.GetProperty("findings").EnumerateArray());
        Assert.False(result.TryGetProperty("readLimit", out _));
    }

    [Theory]
    [InlineData(false, 0, "first 100 activities")]
    [InlineData(true, 27, "not for the other 2")]
    public async Task StuckWork_WhenNotEverythingCouldBeChecked_DoesNotSayNothingIsStuck(bool allOrphansRead, int campaignsWithWork, string says)
    {
        // Arrange
        var host = StuckHost(expired: [], itemStatus: null, orphans: [], allOrphansRead: allOrphansRead);

        if (campaignsWithWork > 0)
        {
            var campaigns = Enumerable.Range(1, campaignsWithWork).Select(i => ($"c{i}", $"Campaign {i}")).ToArray();
            var items = new Mock<IQueueItemManager>();
            items
                .Setup(manager => manager.CountWaitingByQueueIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<string> ids, CancellationToken _) => ids.ToDictionary(id => id, _ => 1));
            host.WithCampaigns(campaigns);
            host.Services.AddSingleton(items.Object);
        }

        // Act
        var result = await host.RunAsync(new StuckWorkTool());

        // Assert
        Assert.StartsWith("Nothing stuck was found in the part that could be checked", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains(says, result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains(says, result.GetProperty("readLimit").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenWorkWaitsInAStoredQueue_CountsItAsWaitingAndGivesNoCountItDidNotRead()
    {
        // Arrange: what the diagnostics service fills in for a stored queue.
        var diagnosis = new QueueDispatchDiagnostics { QueueId = QueueId, PendingCount = 3 };
        var host = DispatchHost(diagnosis, [], new ActivityQueue { ItemId = QueueId, Name = "Support", Enabled = true });

        // Act
        var result = await host.RunAsync(new DispatchDiagnosticsTool(), ("campaignOrQueue", "Support"));

        // Assert
        var queue = Assert.Single(result.GetProperty("queues").GetProperty("items").EnumerateArray());
        Assert.Equal(3, queue.GetProperty("waiting").GetInt32());
        Assert.False(queue.TryGetProperty("reserved", out _));
        Assert.False(queue.TryGetProperty("assigned", out _));
        Assert.False(queue.TryGetProperty("dialableNow", out _));
    }

    [Theory]
    [InlineData(DispatchBlocker.ScheduledForLater, 50)]
    [InlineData(DispatchBlocker.ScheduledForLater, 20)]
    [InlineData(DispatchBlocker.RetryCoolDown, 50)]
    public async Task DispatchDiagnostics_WhenEveryRecordIsSetForLater_FindsNoProblem(DispatchBlocker blocker, int evaluated)
    {
        // Arrange: 50 callbacks for tomorrow wait in the campaign's queue, and everyone has gone home.
        var diagnosis = new QueueDispatchDiagnostics
        {
            QueueId = _campaignQueueId,
            CampaignId = CampaignId,
            PendingCount = 50,
            WaitingItemCount = 50,
            HeldBackCount = evaluated,
            EvaluatedCount = evaluated,
            Buckets = [new DispatchBucket { Blocker = blocker, Count = evaluated, NextDueUtc = ContactCenterToolHost.Now.AddHours(15) }],
        };

        // Act
        var result = await DispatchHost(diagnosis, []).RunAsync(new DispatchDiagnosticsTool(), ("includeHealthy", "true"));

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal(0, result.GetProperty("quietQueues").GetProperty("total").GetInt32());
        Assert.Contains("working for all of them", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("no work is due", queue.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("None of Campaign 'Lead Generation''s 50 pending", queue.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenRecordsWereNotEvaluated_StillTreatsWorkAsDue()
    {
        // Arrange: the first 20 have no number; the other 30 were not read.
        var diagnosis = new QueueDispatchDiagnostics
        {
            QueueId = _campaignQueueId,
            CampaignId = CampaignId,
            PendingCount = 50,
            WaitingItemCount = 50,
            HeldBackCount = 20,
            EvaluatedCount = 20,
            Buckets = [new DispatchBucket { Blocker = DispatchBlocker.NoDestination, Count = 20 }],
        };

        // Act
        var result = await DispatchHost(diagnosis, []).RunAsync(new DispatchDiagnosticsTool());

        // Assert
        Assert.Contains("NobodySignedIn", ContactCenterToolHost.FindingCodes(result.GetProperty("queues").GetProperty("items")[0]));
    }

    [Theory]
    [InlineData(DialerPacingHealthState.Dialing, null)]
    [InlineData(DialerPacingHealthState.HeldBack, null)]
    [InlineData(DialerPacingHealthState.Stalled, "Pacing.Stalled")]
    public void Analyze_WhenThePacingHealthIsKnown_DoesNotJudgeTheCampaignByItsRoutingDecisions(DialerPacingHealthState state, string finding)
    {
        // Arrange: a predictive dialer that calls ahead of its agents records no routing decision.
        var facts = new QueueDispatchFacts(
            Diagnosis(dialable: 30, waiting: 30),
            "Lead Generation",
            null,
            2,
            2,
            0,
            state.ToString(),
            state == DialerPacingHealthState.Stalled ? 12 : null,
            null,
            ContactCenterToolHost.Now);

        // Act
        var analysis = DispatchAnalyzer.Analyze(facts, ContactCenterToolHost.Times);

        // Assert
        Assert.DoesNotContain(analysis.Findings, entry => entry.Code == "Routing.Quiet");
        Assert.Equal(finding is not null, analysis.Findings.Any(entry => entry.Likelihood == Likelihood.Certain));
        Assert.Equal(finding is not null, finding is not null && analysis.Findings.Any(entry => entry.Code == finding));
    }

    [Fact]
    public async Task DispatchDiagnostics_WhenTheAIWorksTheRecords_DoesNotReportThemAsLostFromTheQueue()
    {
        // Arrange: records loaded for automatic calls are never queued; the automated processor picks them up.
        var diagnosis = new QueueDispatchDiagnostics
        {
            QueueId = _campaignQueueId,
            CampaignId = CampaignId,
            PendingCount = 200,
            HeldBackCount = 200,
            EvaluatedCount = 200,
            Buckets = [new DispatchBucket { Blocker = DispatchBlocker.NotQueued, Count = 200 }],
            ActivityMix = [new DispatchActivityGroup { InteractionType = nameof(ActivityInteractionType.Automated), Count = 200 }],
        };

        // Act
        var result = await DispatchHost(diagnosis, []).RunAsync(new DispatchDiagnosticsTool(), ("includeHealthy", "true"));

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal(["HandledByAI"], ContactCenterToolHost.FindingCodes(queue));
        Assert.Equal(200, queue.GetProperty("workedByAI").GetInt32());
        Assert.Equal(0, queue.GetProperty("heldBack").GetInt32());
        Assert.Contains("is working", queue.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentRoster_WhenAnAvailableAgentHasNoPhoneOpen_DoesNotCountThemAsReadyForWork()
    {
        // Arrange
        var ready = ContactCenterToolHost.Agent("ready", "ready", AgentPresenceStatus.Available, QueueId);
        var noPhone = ContactCenterToolHost.Agent("silent", "silent", AgentPresenceStatus.Available, QueueId);
        var host = new ContactCenterToolHost().HasNoPhoneOpen(noPhone);
        host.WithAvailability(
            [ready, noPhone],
            [ContactCenterToolHost.LiveSession(ready, QueueId), ContactCenterToolHost.LiveSession(noPhone, QueueId)],
            new Dictionary<string, int>(),
            queues: [new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true }]);

        // Act
        var result = await host.RunAsync(new AgentRosterTool());

        // Assert
        var verdict = result.GetProperty("verdict").GetString();
        Assert.Contains("2 of them are Available and 1 can be offered work right now", verdict, StringComparison.Ordinal);
        Assert.Contains("1 Available agent(s) have no phone open", verdict, StringComparison.Ordinal);
        var row = Assert.Single(result.GetProperty("agents").GetProperty("items").EnumerateArray(), agent => agent.TryGetProperty("noPhoneOpen", out _));
        Assert.Equal("silent", row.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ListConfiguration_ListsOfferTimeoutsAndWhetherEachIsTurnedOn()
    {
        // Arrange
        var host = ConfigurationHost();

        // Act
        var result = await host.RunAsync(new ListConfigurationTool());

        // Assert
        var profile = result.GetProperty("profiles").GetProperty("items")[0];
        Assert.Equal("Preview", profile.GetProperty("mode").GetString());
        Assert.Equal(45, profile.GetProperty("offerTimeoutSeconds").GetInt32());
        Assert.Equal(60, profile.GetProperty("retryDelayMinutes").GetInt32());

        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal(30, queue.GetProperty("offerTimeoutSeconds").GetInt32());
        Assert.False(queue.GetProperty("enabled").GetBoolean());
        Assert.Contains("hands nobody work", queue.GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.Equal("Lead Generation", result.GetProperty("campaigns").GetProperty("items")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task ListConfiguration_WhenTheSupervisorMayNotManageQueuesOrTheDialer_ListsNamesWithoutSettings()
    {
        // Arrange: what the Supervisor role holds by default.
        var host = ConfigurationHost()
            .WithoutPermission(ContactCenterPermissions.ManageDialer)
            .WithoutPermission(ContactCenterPermissions.ManageQueues);

        // Act
        var result = await host.RunAsync(new ListConfigurationTool());

        // Assert
        var queue = result.GetProperty("queues").GetProperty("items")[0];
        Assert.Equal("Preview", queue.GetProperty("name").GetString());
        Assert.False(queue.GetProperty("enabled").GetBoolean());
        Assert.False(queue.TryGetProperty("offerTimeoutSeconds", out _));
        Assert.False(queue.TryGetProperty("routingStrategy", out _));
        Assert.False(result.TryGetProperty("profiles", out _));
        Assert.DoesNotContain("Preview dialing", result.ToString(), StringComparison.Ordinal);
        Assert.Equal("Lead Generation", result.GetProperty("campaigns").GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal(2, result.GetProperty("notes").GetArrayLength());
    }

    [Fact]
    public async Task ListConfiguration_WhenTheDialerProfilesAreAskedFor_NeedsThePermissionToManageTheDialer()
    {
        // Arrange
        var supervisor = ConfigurationHost().WithoutPermission(ContactCenterPermissions.ManageDialer);

        // Act
        var refused = await supervisor.DecideAsync(ListConfigurationTool.ToolName, ("section", "Profiles"));
        var queues = await supervisor.DecideAsync(ListConfigurationTool.ToolName, ("section", "queues"));
        var allowed = await ConfigurationHost().DecideAsync(ListConfigurationTool.ToolName, ("section", "profiles"));

        // Assert
        Assert.False(refused.IsAllowed);
        Assert.Contains("manage the contact center dialer", refused.Reason, StringComparison.Ordinal);
        Assert.True(queues.IsAllowed);
        Assert.True(allowed.IsAllowed);
    }

    [Fact]
    public async Task ListConfiguration_WhenAQueueAndACampaignAreNotOverseen_LeavesThemOut()
    {
        // Arrange
        var host = ConfigurationHost().DoesNotOversee(QueueId).DoesNotOversee(_campaignQueueId);

        // Act
        var result = await host.RunAsync(new ListConfigurationTool());

        // Assert
        Assert.Equal(0, result.GetProperty("queues").GetProperty("total").GetInt32());
        Assert.Equal(0, result.GetProperty("campaigns").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ListConfiguration_WhenNoPolicyCheckedTheCaller_ShowsNoSetting()
    {
        // Act
        var result = await new ListConfigurationTool().InvokeAsync(ConfigurationHost().Arguments(), TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("offerTimeoutSeconds", Assert.IsType<string>(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentRoster_WhenAnAgentAlsoWorksInAQueueNotOverseen_NamesNeitherThatQueueNorItsWork()
    {
        // Arrange: two chats of two allowed, one from a queue this person does not oversee.
        var agent = ContactCenterToolHost.Agent("maria", "maria", AgentPresenceStatus.Busy, QueueId, "q-payroll");
        agent.MaxConcurrentInteractions = 2;
        var elsewhere = ContactCenterToolHost.Agent("omar", "omar", AgentPresenceStatus.Available, "q-payroll");
        var host = new ContactCenterToolHost().DoesNotOversee("q-payroll");
        host.WithAvailability(
            [agent, elsewhere],
            [ContactCenterToolHost.LiveSession(agent, QueueId, "q-payroll")],
            new Dictionary<string, int> { [agent.ItemId] = 2 },
            activeInteractions:
            [
                new Interaction { ItemId = "int-mine", ActivityItemId = "act-mine", AgentId = agent.ItemId, QueueId = QueueId, Channel = InteractionChannel.Chat }.RestorePersistedStatus(InteractionStatus.Connected),
                new Interaction { ItemId = "int-hidden", ActivityItemId = "act-hidden", AgentId = agent.ItemId, QueueId = "q-payroll", Channel = InteractionChannel.Chat }.RestorePersistedStatus(InteractionStatus.Connected),
            ],
            queues:
            [
                new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true },
                new ActivityQueue { ItemId = "q-payroll", Name = "Payroll", Enabled = true },
            ]);

        // Act
        var result = await host.RunAsync(new AgentRosterTool());
        var notOverseen = await host.RunAsync(new AgentRosterTool(), ("campaignOrQueue", "Pay"));

        // Assert: the work still counts, so the agent is not said to have room.
        var row = Assert.Single(result.GetProperty("agents").GetProperty("items").EnumerateArray());
        Assert.Equal("maria", row.GetProperty("name").GetString());
        Assert.Equal(2, row.GetProperty("activeInteractions").GetInt32());
        Assert.Equal("int-mine", Assert.Single(row.GetProperty("currentWork").EnumerateArray()).GetProperty("interactionId").GetString());
        Assert.Equal("Preview", Assert.Single(row.GetProperty("signedInQueues").EnumerateArray()).GetString());
        Assert.True(row.GetProperty("alsoSignedInToWorkYouDoNotOversee").GetBoolean());
        Assert.DoesNotContain("Payroll", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("omar", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("don't oversee any", notOverseen.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentRoster_SaysWhoCanActuallyBeOfferedWorkNow()
    {
        // Arrange: ready is Available with a live session; ghost is Available with no session; away is signed in but Away.
        var ready = ContactCenterToolHost.Agent("ready", "ready", AgentPresenceStatus.Available, QueueId);
        var ghost = ContactCenterToolHost.Agent("ghost", "ghost", AgentPresenceStatus.Available, QueueId);
        var away = ContactCenterToolHost.Agent("away", "away", AgentPresenceStatus.Away, QueueId);
        var host = new ContactCenterToolHost();
        host.WithAvailability(
            [ready, ghost, away],
            [ContactCenterToolHost.LiveSession(ready, QueueId), ContactCenterToolHost.LiveSession(away, QueueId)],
            new Dictionary<string, int>(),
            queues: [new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true }]);

        // Act
        var result = await host.RunAsync(new AgentRosterTool());

        // Assert
        var verdict = result.GetProperty("verdict").GetString();
        Assert.Contains("3 of 3 agent(s) are signed in", verdict, StringComparison.Ordinal);
        Assert.Contains("2 of them are Available and 1 can be offered work right now", verdict, StringComparison.Ordinal);
        Assert.Contains("1 Available agent(s) have no live session", verdict, StringComparison.Ordinal);
        Assert.Equal(3, result.GetProperty("agents").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task AgentRoster_WhenNobodyIsSignedIn_SaysSoAndHowToListEveryAgent()
    {
        // Arrange
        var agent = ContactCenterToolHost.Agent("idle", "idle", AgentPresenceStatus.Offline);
        var host = new ContactCenterToolHost();
        host.WithAvailability([agent], [], new Dictionary<string, int>());

        // Act
        var result = await host.RunAsync(new AgentRosterTool());

        // Assert
        Assert.Contains("No agent is signed in", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("signedInOnly false", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentRoster_WhenThePresenceIsNotOneWeKnow_SaysWhichAreValid()
    {
        // Arrange
        var host = new ContactCenterToolHost();
        host.WithAvailability([], [], new Dictionary<string, int>());

        // Act
        var result = await host.RunAsync(new AgentRosterTool(), ("presence", "Vacationing"));

        // Assert
        Assert.Contains("Available", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    private static QueueDispatchDiagnostics Diagnosis(int dialable, int waiting, int? pending = null)
        => new()
        {
            QueueId = _campaignQueueId,
            CampaignId = CampaignId,
            PendingCount = pending ?? dialable + waiting,
            WaitingItemCount = waiting,
            DialableNowCount = dialable,
            EvaluatedCount = dialable,
            Buckets = dialable > 0 ? [new DispatchBucket { Blocker = DispatchBlocker.DialableNow, Count = dialable }] : [],
        };

    private static ContactCenterToolHost ConfigurationHost()
    {
        var host = new ContactCenterToolHost()
            .WithQueues(new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = false, ReservationTimeoutSeconds = 30 })
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents();
        var profiles = new Mock<IDialerProfileManager>();
        profiles
            .Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<DialerProfile> { new() { ItemId = "p1", Name = "Preview dialing", Mode = DialerMode.Preview, Enabled = true, PreviewOfferTimeoutSeconds = 45, MaxAttempts = 3, RetryDelayMinutes = 60 } });
        host.Services.AddSingleton(profiles.Object);

        return host;
    }

    private static ContactCenterToolHost DispatchHost(QueueDispatchDiagnostics diagnosis, IReadOnlyList<AgentProfile> agents, params ActivityQueue[] queues)
    {
        var host = new ContactCenterToolHost()
            .WithQueues(queues)
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents([.. agents])
            .WithDecisionLog();
        var diagnostics = new Mock<IDialerDispatchDiagnosticsService>();
        diagnostics
            .Setup(service => service.DiagnoseAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> ids, CancellationToken _) => (IReadOnlyList<QueueDispatchDiagnostics>)[.. ids.Select(_ => diagnosis)]);
        host.Services.AddSingleton(diagnostics.Object);

        return host;
    }

    private static ContactCenterToolHost StuckHost(
        IReadOnlyList<ActivityReservation> expired,
        QueueItemStatus? itemStatus,
        IReadOnlyList<OrphanedActivity> orphans,
        IReadOnlyList<AgentProfile> agents = null,
        string callQueueId = null,
        bool allOrphansRead = true)
    {
        var host = new ContactCenterToolHost()
            .WithQueues(new ActivityQueue { ItemId = QueueId, Name = "Preview", Enabled = true })
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents([.. agents ?? []]);

        var reservations = new Mock<IActivityReservationManager>();
        reservations
            .Setup(manager => manager.GetExpiredAsync(It.IsAny<DateTime>(), It.IsAny<DateTime?>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpiredReservationPage(expired, null, 0));
        reservations
            .Setup(manager => manager.GetActiveByActivityAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var items = new Mock<IQueueItemManager>();
        items
            .Setup(manager => manager.FindByActivityIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(itemStatus is null ? null : new QueueItem { ItemId = "qi", ActivityItemId = "act-1", QueueId = QueueId }.RestorePersistedStatus(itemStatus.Value));
        items
            .Setup(manager => manager.CountWaitingByQueueIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, int>());

        var recovery = new Mock<IOrphanedActivityRecoveryService>();
        recovery
            .Setup(service => service.FindAsync(It.IsAny<TimeSpan>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrphanedActivitySearch(orphans, allOrphansRead));

        var interactions = new Mock<IInteractionManager>();
        interactions
            .Setup(manager => manager.FindByActivityIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(callQueueId is null ? null : new Interaction { ItemId = "call", QueueId = callQueueId });

        host.Services.AddSingleton(reservations.Object);
        host.Services.AddSingleton(items.Object);
        host.Services.AddSingleton(recovery.Object);
        host.Services.AddSingleton(interactions.Object);

        var staleWork = new Mock<IStaleAgentWorkService>();
        staleWork
            .Setup(service => service.DetectAsync(It.IsAny<IReadOnlyCollection<AgentProfile>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, StaleAgentWork>());
        host.Services.AddSingleton(staleWork.Object);

        return host;
    }
}
