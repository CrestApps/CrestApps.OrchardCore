using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// Regression for the drain: 103 hand-created preview activities had an empty channel, so the dialer suppressed every one as
/// NoDestination within four seconds, failed them for good, and the preview queue was empty.
/// </summary>
public sealed class DecisionLogToolTests
{
    private const string CampaignId = "leadgen";

    private static readonly string _campaignQueueId = ContactCenterConstants.CampaignQueue.CreateId(CampaignId);
    private static readonly DateTime _start = ContactCenterToolHost.Now.AddHours(-3);

    [Fact]
    public async Task InvokeAsync_WhenManyRecordsWereSuppressedAsNoDestinationInSeconds_CallsOutTheDrain()
    {
        // Arrange
        var host = HostFor([.. Suppressions(count: 103, spread: TimeSpan.FromSeconds(4), DialerSuppressionReason.NoDestination)]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        Assert.Equal("Drain.NoDestination", ContactCenterToolHost.FindingCodes(result)[0]);

        var drain = result.GetProperty("findings")[0];
        Assert.Equal("certain", drain.GetProperty("likelihood").GetString());
        Assert.Equal(103, drain.GetProperty("facts").GetProperty("activities").GetInt32());
        Assert.Equal(4, drain.GetProperty("facts").GetProperty("seconds").GetInt32());
        Assert.Contains("Lead Generation", drain.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("fails a record with no number for good", drain.GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("drain", result.GetProperty("verdict").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(103, result.GetProperty("byReason").GetProperty("items")[0].GetProperty("decisions").GetInt32());
        Assert.Equal("NoDestination", result.GetProperty("byReason").GetProperty("items")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheSameSuppressionsAreSpreadOverHours_DoesNotCallItADrain()
    {
        // Arrange: one a minute for 103 minutes is a trickle, not a burst.
        var host = HostFor([.. Suppressions(count: 103, spread: TimeSpan.FromMinutes(102), DialerSuppressionReason.NoDestination)]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        Assert.DoesNotContain("Drain.NoDestination", ContactCenterToolHost.FindingCodes(result));
        Assert.Contains("Suppressed.NoDestination", ContactCenterToolHost.FindingCodes(result));
    }

    [Fact]
    public async Task InvokeAsync_WhenFilteredByReasonAndActivity_ReturnsOnlyThoseDecisions()
    {
        // Arrange
        var entries = Suppressions(count: 20, spread: TimeSpan.FromSeconds(2), DialerSuppressionReason.NoDestination)
            .Concat(Suppressions(count: 5, spread: TimeSpan.FromSeconds(2), DialerSuppressionReason.RetryCoolDown, prefix: "cool"))
            .ToArray();
        var host = HostFor(entries);

        // Act
        var result = await host.RunAsync(new DecisionLogTool(), ("reason", "RetryCoolDown"));
        var single = await HostFor(entries).RunAsync(new DecisionLogTool(), ("activityId", "act-3"));

        // Assert
        Assert.Equal(5, result.GetProperty("matchingDecisions").GetInt32());
        Assert.Equal(1, single.GetProperty("matchingDecisions").GetInt32());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheSupervisorDoesNotOverseeTheCampaign_AnswersAsIfItHadNoDecisions()
    {
        // Arrange
        var host = HostFor([.. Suppressions(count: 12, spread: TimeSpan.FromSeconds(2), DialerSuppressionReason.NoDestination)]);
        host.DoesNotOversee(_campaignQueueId);

        // Act
        var hidden = await host.RunAsync(new DecisionLogTool());
        var empty = await HostFor([]).RunAsync(new DecisionLogTool());

        // Assert: nothing tells that decisions were left out, let alone how many.
        Assert.Equal(empty.ToString(), hidden.ToString());
        Assert.Contains("are not included", hidden.GetProperty("scope").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("campaign", "Lead")]
    [InlineData("queue", "Pay")]
    [InlineData("agent", "omar")]
    public async Task InvokeAsync_WhenTheNameIsOfSomethingNotOverseen_AnswersAsForANameThatDoesNotExist(string filter, string name)
    {
        // Arrange
        var host = new ContactCenterToolHost()
            .WithQueues(new ActivityQueue { ItemId = "q-payroll", Name = "Payroll", Enabled = true })
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents(
                ContactCenterToolHost.Agent("a1", "omar one", AgentPresenceStatus.Available, "q-payroll"),
                ContactCenterToolHost.Agent("a2", "omar two", AgentPresenceStatus.Available, "q-payroll"))
            .WithDecisionLog()
            .DoesNotOversee("q-payroll")
            .DoesNotOversee(_campaignQueueId);

        // Act
        var notOverseen = await host.RunAsync(new DecisionLogTool(), (filter, name));
        var missing = await host.RunAsync(new DecisionLogTool(), (filter, "zzz"));

        // Assert
        Assert.Equal(missing.GetProperty("error").GetString().Replace("zzz", name, StringComparison.Ordinal), notOverseen.GetProperty("error").GetString());
    }

    [Fact]
    public async Task InvokeAsync_WhenTheLogIsEmpty_SaysNothingWasRecordedInsteadOfGuessing()
    {
        // Arrange
        var host = HostFor([]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        Assert.Contains("No dialer decisions match", result.GetProperty("verdict").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenADecisionsTimesHaveNoKindAsIndexRowsDo_WritesThemInThePersonsTimeZone()
    {
        // Arrange: the database gives an index row's times back with no kind, though they were stored in UTC.
        var entry = Suppressions(count: 1, spread: TimeSpan.Zero, DialerSuppressionReason.NoDestination).Single();
        entry.OccurredUtc = DateTime.SpecifyKind(_start, DateTimeKind.Unspecified);
        entry.LastSeenUtc = entry.OccurredUtc;
        var host = HostFor([entry]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        var decision = result.GetProperty("recent").GetProperty("items")[0];
        Assert.Equal("2026-11-06T10:00:00-05:00", decision.GetProperty("first").GetString());
        Assert.Equal("2026-11-06T10:00:00-05:00", decision.GetProperty("last").GetString());
        Assert.Equal("America/New_York", result.GetProperty("timeZone").GetString());
        Assert.Contains("2026-11-06 10:00:00", result.GetProperty("findings")[0].GetProperty("summary").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-11-06T09:30", "2026-11-06T10:30", 1)]
    [InlineData("2026-11-06T09:30:00-05:00", "2026-11-06T10:30:00-05:00", 1)]
    [InlineData("2026-11-06T14:30:00Z", "2026-11-06T15:30:00Z", 1)]
    [InlineData("2026-11-06", "2026-11-06", 1)]
    [InlineData("2026-11-06T14:30", "2026-11-06T15:30", 0)]
    public async Task InvokeAsync_WhenGivenAPeriod_ReadsItInThePersonsTimeZone(string from, string to, int expected)
    {
        // Arrange: one decision at 15:00 UTC, which is 10:00 for the supervisor.
        var host = HostFor([.. Suppressions(count: 1, spread: TimeSpan.Zero, DialerSuppressionReason.NoDestination)]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool(), ("from", from), ("to", to));

        // Assert
        Assert.Equal(expected, result.GetProperty("matchingDecisions").GetInt32());
    }

    [Fact]
    public async Task InvokeAsync_WhenThePeriodIsLongerThanSevenDays_SaysWhichPartWasRead()
    {
        // Arrange: one decision inside the last seven days, one long before them.
        var old = Suppressions(count: 1, spread: TimeSpan.Zero, DialerSuppressionReason.NoDestination, prefix: "old").Single();
        old.OccurredUtc = ContactCenterToolHost.Now.AddDays(-30);
        old.LastSeenUtc = old.OccurredUtc;
        var host = HostFor([old, .. Suppressions(count: 1, spread: TimeSpan.Zero, DialerSuppressionReason.NoDestination)]);

        // Act
        var clipped = await host.RunAsync(new DecisionLogTool(), ("from", "2026-10-01"));
        var whole = await host.RunAsync(new DecisionLogTool(), ("from", "2026-11-01"));

        // Assert
        Assert.Equal(1, clipped.GetProperty("matchingDecisions").GetInt32());
        Assert.StartsWith("Only the last 7 days of the period were read, from 2026-10-30 14:00:00 to 2026-11-06 13:00:00.", clipped.GetProperty("verdict").GetString(), StringComparison.Ordinal);
        Assert.Contains("Nothing from 2026-10-01 00:00:00", clipped.GetProperty("periodNote").GetString(), StringComparison.Ordinal);
        Assert.False(whole.TryGetProperty("periodNote", out _));
    }

    [Theory]
    [InlineData("a1", true, 1)]
    [InlineData("a1", false, 0)]
    [InlineData(null, true, 0)]
    [InlineData("gone", true, 0)]
    public async Task InvokeAsync_WhenADecisionIsAboutWorkInNoQueue_ShowsItOnlyToWhoOverseesAQueueItsAgentIsSignedInTo(string agentId, bool overseesTheAgentsQueue, int expected)
    {
        // Arrange: an agent dialed a record of no campaign by hand and it was suppressed.
        var entry = Suppressions(count: 1, spread: TimeSpan.Zero, DialerSuppressionReason.NoDestination).Single();
        entry.CampaignId = null;
        entry.QueueId = null;
        entry.AgentId = agentId;
        var host = HostFor([entry]).WithAgents(ContactCenterToolHost.Agent("a1", "maria", AgentPresenceStatus.Available, "q-support"));

        if (!overseesTheAgentsQueue)
        {
            host.DoesNotOversee("q-support");
        }

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        Assert.Equal(expected, result.GetProperty("matchingDecisions").GetInt32());
        Assert.Equal(expected == 1, result.ToString().Contains("act-0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvokeAsync_WhenThePeriodIsNotADate_SaysSoInsteadOfAnsweringForAnotherPeriod()
    {
        // Arrange
        var host = HostFor([]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool(), ("from", "this morning"));

        // Assert
        Assert.StartsWith("from must be a date", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WhenRoutingPickedAnAgent_DoesNotSayItFoundNothingToAssign()
    {
        // Arrange: routing stores its reasons as sentences, not as names.
        var host = HostFor([Routing("act-1", ActivityRoutingReasons.Selected, 2), Routing("act-2", ActivityRoutingReasons.NoAgentsAvailable, 7)]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool());

        // Assert
        Assert.Equal(["Routing.NoAgentsAvailable"], ContactCenterToolHost.FindingCodes(result));
        Assert.Contains("nothing to assign 7 time(s) with reason NoAgentsAvailable", result.GetProperty("findings")[0].GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Contains("none was available", result.GetProperty("findings")[0].GetProperty("summary").GetString(), StringComparison.Ordinal);
        Assert.Equal("9 decision(s): 7 x NoAgentsAvailable, 2 x Selected.", result.GetProperty("verdict").GetString());
    }

    [Theory]
    [InlineData("NoAgentsAvailable")]
    [InlineData("noagentsavailable")]
    [InlineData(ActivityRoutingReasons.NoAgentsAvailable)]
    public async Task InvokeAsync_WhenFilteredByARoutingReason_FindsItByItsName(string reason)
    {
        // Arrange
        var host = HostFor([Routing("act-1", ActivityRoutingReasons.Selected, 2), Routing("act-2", ActivityRoutingReasons.NoAgentsAvailable, 7)]);

        // Act
        var result = await host.RunAsync(new DecisionLogTool(), ("reason", reason));

        // Assert
        Assert.Equal(7, result.GetProperty("matchingDecisions").GetInt32());
    }

    [Fact]
    public void Reasons_EveryRoutingReasonHasANameAndAMeaning()
    {
        // Act & Assert: a reason added to routing needs its words here too.
        Assert.All(ActivityRoutingReasons.All, reason =>
        {
            Assert.NotEqual(reason, DecisionPatterns.NameOf(reason));
            Assert.Equal(reason, DecisionPatterns.StoredReason(DecisionPatterns.NameOf(reason)));
            Assert.NotNull(DecisionPatterns.Explain(reason));
        });
    }

    private static DialerDecisionIndex Routing(string activityId, string reason, int occurrences)
        => new()
        {
            EventType = ContactCenterConstants.Events.RoutingDecisionMade,
            Reason = reason,
            CampaignId = CampaignId,
            QueueId = _campaignQueueId,
            ActivityItemId = activityId,
            OccurrenceCount = occurrences,
            OccurredUtc = _start,
            LastSeenUtc = _start,
        };

    private static ContactCenterToolHost HostFor(DialerDecisionIndex[] entries)
        => new ContactCenterToolHost()
            .WithQueues()
            .WithCampaigns((CampaignId, "Lead Generation"))
            .WithAgents()
            .WithDecisionLog(entries);

    private static IEnumerable<DialerDecisionIndex> Suppressions(int count, TimeSpan spread, DialerSuppressionReason reason, string prefix = "act")
    {
        for (var i = 0; i < count; i++)
        {
            var at = _start + (spread * i / Math.Max(1, count - 1));

            yield return new DialerDecisionIndex
            {
                EventType = ContactCenterConstants.Events.DialSuppressed,
                Reason = reason.ToString(),
                CampaignId = CampaignId,
                QueueId = _campaignQueueId,
                ActivityItemId = $"{prefix}-{i}",
                OccurrenceCount = 1,
                OccurredUtc = at,
                LastSeenUtc = at,
            };
        }
    }
}
