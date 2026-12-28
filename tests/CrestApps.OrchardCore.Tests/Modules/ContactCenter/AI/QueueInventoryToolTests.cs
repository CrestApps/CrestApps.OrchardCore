using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Models.Dispatch;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Reports.Models;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// Regression for the campaign that had no queue at all: its pending records were assigned to users for manual work or in no
/// queue, so no agent could ever be offered one, and nothing said so.
/// </summary>
public sealed class QueueInventoryToolTests
{
    private const string CampaignId = "leadgen";

    private static readonly string _campaignQueueId = ContactCenterConstants.CampaignQueue.CreateId(CampaignId);

    [Fact]
    public async Task InvokeAsync_WhenACampaignHasNoQueueAndItsRecordsAreAssignedForManualWork_SaysNoQueueHoldsThem()
    {
        // Arrange: 120 pending records, none in a queue; 87 are on users' own lists and 33 are in no queue at all.
        var summary = new DialerCampaignDispatchSummary
        {
            CampaignId = CampaignId,
            PendingCount = 120,
            HeldBackCount = 120,
            AssignedToUserCount = 87,
            NotInAnyQueueCount = 33,
            Buckets =
            [
                new DispatchBucket { Blocker = DispatchBlocker.AssignedToUser, Count = 87 },
                new DispatchBucket { Blocker = DispatchBlocker.NotQueued, Count = 33 },
            ],
        };
        var host = HostFor(summary, [new DialerQueueInventoryRow { CampaignId = CampaignId, PendingCount = 120, NotInAnyQueueCount = 120 }]);

        // Act
        var result = await host.RunAsync(new QueueInventoryTool());

        // Assert
        var campaign = result.GetProperty("campaigns").GetProperty("items")[0];
        Assert.Equal(120, campaign.GetProperty("pending").GetInt32());
        Assert.Equal(87, campaign.GetProperty("assignedToUserForManualWork").GetInt32());
        Assert.Equal(33, campaign.GetProperty("notInAnyQueue").GetInt32());
        Assert.Equal(0, campaign.GetProperty("dialableNow").GetInt32());
        Assert.Equal(0, campaign.GetProperty("queue").GetProperty("waiting").GetInt32());
        Assert.Equal("NoQueue", ContactCenterToolHost.FindingCodes(campaign)[0]);
        Assert.Contains("no queue holds any of them", campaign.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("1 of them have a problem", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenACampaignHasNothingPending_ListsItByNameSoItIsNotMistakenForMissing()
    {
        // Arrange
        var host = HostFor(null, []);

        // Act
        var result = await host.RunAsync(new QueueInventoryTool());

        // Assert
        Assert.Equal("Lead Generation", result.GetProperty("campaignsWithNothingPending").GetProperty("items")[0].GetString());
        Assert.Contains("has no pending records", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheSupervisorDoesNotOverseeTheCampaign_RefusesToShowIt()
    {
        // Arrange
        var host = HostFor(new DialerCampaignDispatchSummary { CampaignId = CampaignId, PendingCount = 5 }, []);
        host.DoesNotOversee(_campaignQueueId);

        // Act
        var result = await host.RunAsync(new QueueInventoryTool());

        // Assert
        Assert.Contains("don't oversee", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheNameIsOfACampaignNotOverseen_AnswersAsForANameThatDoesNotExist()
    {
        // Arrange
        var host = HostFor(new DialerCampaignDispatchSummary { CampaignId = CampaignId, PendingCount = 5 }, []);
        host.DoesNotOversee(_campaignQueueId);

        // Act
        var notOverseen = await host.RunAsync(new QueueInventoryTool(), ("campaignOrQueue", "Lead"));
        var missing = await host.RunAsync(new QueueInventoryTool(), ("campaignOrQueue", "zzz"));

        // Assert
        Assert.Equal(missing.GetProperty("error").GetString().Replace("zzz", "Lead", StringComparison.Ordinal), notOverseen.GetProperty("error").GetString());
    }

    [Fact]
    public void Analyze_WhenCampaignHasAQueueWithDialableWorkAndAgentsAvailable_FindsNothingWrong()
    {
        // Arrange
        var summary = new DialerCampaignDispatchSummary { CampaignId = CampaignId, PendingCount = 10, DialableNowCount = 10 };
        var rows = new[] { new DialerQueueInventoryRow { CampaignId = CampaignId, QueueId = _campaignQueueId, WaitingCount = 10, PendingCount = 10, DialableNowCount = 10 } };

        // Act
        var analysis = CampaignInventoryAnalyzer.Analyze(new CampaignInventoryFacts(CampaignId, "Lead Generation", summary, rows, 3, 2, 1), ContactCenterToolHost.Times);

        // Assert
        Assert.DoesNotContain(analysis.Findings, finding => finding.Likelihood is Likelihood.Certain or Likelihood.Likely);
        Assert.Equal("Dialable", analysis.Findings[0].Code);
    }

    [Theory]
    [InlineData(2, "AgentsBusy", Likelihood.Informational)]
    [InlineData(0, "NoAvailableAgent", Likelihood.Likely)]
    public void Analyze_WhenNoAgentIsAvailable_OnlyCallsItAProblemWhenNobodyIsAtWork(int busyAgents, string code, string likelihood)
    {
        // Arrange
        var summary = new DialerCampaignDispatchSummary { CampaignId = CampaignId, PendingCount = 10, DialableNowCount = 10 };
        var rows = new[] { new DialerQueueInventoryRow { CampaignId = CampaignId, QueueId = _campaignQueueId, WaitingCount = 8, ReservedCount = 2, PendingCount = 10, DialableNowCount = 10 } };

        // Act
        var analysis = CampaignInventoryAnalyzer.Analyze(new CampaignInventoryFacts(CampaignId, "Lead Generation", summary, rows, 2, 0, busyAgents), ContactCenterToolHost.Times);

        // Assert
        Assert.Equal((code, likelihood), (analysis.Findings[0].Code, analysis.Findings[0].Likelihood));
    }

    [Fact]
    public void Analyze_WhenWorkIsDialableButNobodyIsSignedIn_SaysSo()
    {
        // Arrange
        var summary = new DialerCampaignDispatchSummary { CampaignId = CampaignId, PendingCount = 10, DialableNowCount = 10 };
        var rows = new[] { new DialerQueueInventoryRow { CampaignId = CampaignId, QueueId = _campaignQueueId, WaitingCount = 10, PendingCount = 10, DialableNowCount = 10 } };

        // Act
        var analysis = CampaignInventoryAnalyzer.Analyze(new CampaignInventoryFacts(CampaignId, "Lead Generation", summary, rows, 0, 0, 0), ContactCenterToolHost.Times);

        // Assert
        Assert.Equal("NobodySignedIn", analysis.Findings[0].Code);
        Assert.Equal(Likelihood.Certain, analysis.Findings[0].Likelihood);
    }

    [Theory]
    [InlineData(12, false, "1 queue(s) have work waiting: 'Support' 12 with no agent signed in to it.")]
    [InlineData(12, true, "1 queue(s) have work waiting: 'Support' 12.")]
    [InlineData(0, false, "Nothing is waiting in queue 'Support'.")]
    public async Task InvokeAsync_WhenAStoredQueueIsAskedAbout_AnswersForThatQueue(int waiting, bool attended, string verdict)
    {
        // Arrange
        var host = HostFor(null, [])
            .WithQueues(new ActivityQueue { ItemId = "q-support", Name = "Support", Enabled = true })
            .WithAgents(attended ? [ContactCenterToolHost.Agent("a1", "maria", AgentPresenceStatus.Busy, "q-support")] : []);
        host.Services.AddSingleton(QueueItems(waiting));

        // Act
        var result = await host.RunAsync(new QueueInventoryTool(), ("campaignOrQueue", "Support"));

        // Assert
        Assert.Equal(verdict, result.GetProperty("verdict").GetString());
        Assert.Equal(waiting, result.GetProperty("queues").GetProperty("items")[0].GetProperty("waiting").GetInt32());
    }

    [Fact]
    public async Task InvokeAsync_WhenQueuesAndCampaignsAreInScope_TheVerdictCoversBoth()
    {
        // Arrange
        var host = HostFor(null, []).WithQueues(new ActivityQueue { ItemId = "q-support", Name = "Support", Enabled = true });
        host.Services.AddSingleton(QueueItems(4));

        // Act
        var result = await host.RunAsync(new QueueInventoryTool());

        // Assert
        Assert.Equal(
            "1 queue(s) have work waiting: 'Support' 4 with no agent signed in to it. Campaign 'Lead Generation' has no pending records.",
            result.GetProperty("verdict").GetString());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheAIWorksTheRecords_DoesNotSayNoQueueHoldsThem()
    {
        // Arrange: 200 automatic AI calls, which are never queued, beside 10 records agents can be offered.
        var summary = new DialerCampaignDispatchSummary
        {
            CampaignId = CampaignId,
            PendingCount = 210,
            DialableNowCount = 10,
            HeldBackCount = 200,
            NotInAnyQueueCount = 200,
            Buckets = [new DispatchBucket { Blocker = DispatchBlocker.NotQueued, Count = 200 }],
        };
        var rows = new[]
        {
            new DialerQueueInventoryRow { CampaignId = CampaignId, QueueId = _campaignQueueId, WaitingCount = 10, PendingCount = 10, DialableNowCount = 10 },
            new DialerQueueInventoryRow
            {
                CampaignId = CampaignId,
                PendingCount = 200,
                NotInAnyQueueCount = 200,
                ActivityMix = [new DispatchActivityGroup { InteractionType = nameof(ActivityInteractionType.Automated), Count = 200 }],
            },
        };
        var agent = ContactCenterToolHost.Agent("a1", "maria");
        agent.CampaignIds = [CampaignId];

        // Act
        var result = await HostFor(summary, rows).WithAgents(agent).RunAsync(new QueueInventoryTool());

        // Assert
        var campaign = result.GetProperty("campaigns").GetProperty("items")[0];
        Assert.Contains("HandledByAI", ContactCenterToolHost.FindingCodes(campaign));
        Assert.DoesNotContain("NotInAnyQueue", ContactCenterToolHost.FindingCodes(campaign));
        Assert.Equal(200, campaign.GetProperty("workedByAI").GetInt32());
        Assert.Equal(0, campaign.GetProperty("notInAnyQueue").GetInt32());
        Assert.Contains("0 of them have a problem", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Analyze_WhenEveryRecordIsSetForLater_SaysWhenWithoutCallingItAProblem()
    {
        // Arrange
        var summary = new DialerCampaignDispatchSummary
        {
            CampaignId = CampaignId,
            PendingCount = 50,
            HeldBackCount = 50,
            ScheduledForLaterCount = 50,
            NextDueUtc = ContactCenterToolHost.Now.AddHours(15),
            Buckets = [new DispatchBucket { Blocker = DispatchBlocker.ScheduledForLater, Count = 50, NextDueUtc = ContactCenterToolHost.Now.AddHours(15) }],
        };
        var rows = new[] { new DialerQueueInventoryRow { CampaignId = CampaignId, QueueId = _campaignQueueId, WaitingCount = 50, PendingCount = 50 } };

        // Act
        var analysis = CampaignInventoryAnalyzer.Analyze(new CampaignInventoryFacts(CampaignId, "Lead Generation", summary, rows, 0, 0, 0), ContactCenterToolHost.Times);

        // Assert
        Assert.DoesNotContain(analysis.Findings, finding => finding.Likelihood is Likelihood.Certain or Likelihood.Likely);
        Assert.Contains("None of the 50 pending record(s)", analysis.Verdict, StringComparison.Ordinal);
    }

    private static CrestApps.OrchardCore.ContactCenter.Core.Services.IQueueItemManager QueueItems(int waiting)
    {
        var items = new Mock<CrestApps.OrchardCore.ContactCenter.Core.Services.IQueueItemManager>();
        items
            .Setup(manager => manager.CountWaitingByQueueIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<string> ids, CancellationToken _) => ids.ToDictionary(id => id, _ => waiting));

        return items.Object;
    }

    private static ContactCenterToolHost HostFor(DialerCampaignDispatchSummary summary, IList<DialerQueueInventoryRow> rows)
    {
        var host = new ContactCenterToolHost()
            .WithQueues()
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents();

        var inventory = new Mock<IDialerQueueInventoryService>();
        inventory
            .Setup(service => service.GetInventoryAsync(It.IsAny<DialerQueueInventoryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DialerQueueInventory
            {
                GeneratedUtc = ContactCenterToolHost.Now,
                Campaigns = summary is null ? [] : [summary],
                Rows = rows,
            });
        host.Services.AddSingleton(inventory.Object);
        host.Services.AddSingleton(new Mock<CrestApps.OrchardCore.ContactCenter.Core.Services.IQueueItemManager>().Object);

        return host;
    }
}
