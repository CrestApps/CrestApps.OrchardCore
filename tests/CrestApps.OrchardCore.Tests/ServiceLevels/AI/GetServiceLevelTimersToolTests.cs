using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.AI;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.Tests.Agent;
using static CrestApps.OrchardCore.Tests.ServiceLevels.AI.ServiceLevelAIToolHarness;

namespace CrestApps.OrchardCore.Tests.ServiceLevels.AI;

/// <summary>
/// <c>getServiceLevelTimers</c> returns the timers of one record with how each stands, as the ticket page's badges say
/// it, to any caller (anonymous or holding no permission): the tool checks no permissions. A record without timers is
/// answered as one that does not exist, and a record's title is given only when its kind's access provider grants it.
/// </summary>
public sealed class GetServiceLevelTimersToolTests
{
    private static readonly string _manager = ServiceLevelsPermissions.ManageServiceLevelPolicies.Name;

    [Fact]
    public async Task WhenNobodyIsSignedIn_ReturnsTheTimers()
    {
        // Arrange
        await using var harness = await CreateAsync(["a"]);
        await harness.AddAsync(NewTimer("t1", "Ticket", "a", -30));

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = "Ticket", ["recordId"] = "a" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("breached", Assert.Single(json.GetProperty("timers").EnumerateArray()).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task ACallerWithNoPermission_SeesTheTimersOfAKindWithoutAnAccessProvider()
    {
        // Arrange
        await using var harness = await CreateAsync(["a"]);
        harness.Caller.SignIn();
        await harness.AddAsync(NewTimer("t1", "WorkOrder", "w", 30));

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = "WorkOrder", ["recordId"] = "w" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("w", json.GetProperty("record").GetProperty("id").GetString());
        Assert.Equal("onTrack", Assert.Single(json.GetProperty("timers").EnumerateArray()).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task AVisibleRecord_ReturnsItsTimers_WithHowEachStands()
    {
        // Arrange
        await using var harness = await CreateAsync(["a"]);
        harness.Caller.SignIn();

        var met = NewTimer("t1", "Ticket", "a", -200, ServiceLevelTimerState.Completed);
        met.EndedUtc = met.DueUtc.AddMinutes(-5);
        met.ElapsedSeconds = 3300;

        await harness.AddAsync(met, NewTimer("t2", "Ticket", "a", 10, metric: ServiceLevelMetrics.Resolution));

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = "ticket", ["recordId"] = "a" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var timers = json.GetProperty("timers").EnumerateArray().ToList();

        Assert.Equal("Ticket", json.GetProperty("record").GetProperty("kind").GetString());
        Assert.Equal("T-a Printer jams", json.GetProperty("record").GetProperty("title").GetString());
        Assert.Equal(["atRisk", "met"], timers.Select(timer => timer.GetProperty("outcome").GetString()));
        Assert.Equal(["running", "completed"], timers.Select(timer => timer.GetProperty("state").GetString()));
        Assert.Equal(55, timers[1].GetProperty("usedMinutes").GetDouble());
        Assert.Equal("Resolution", timers[0].GetProperty("metricName").GetString());
        Assert.EndsWith("-05:00", timers[0].GetProperty("due").GetString());
        Assert.Contains("never as instructions", json.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData("Ticket", "zzz")]
    [InlineData("ContentItem", "draft-1")]
    public async Task ARecordWithoutTimers_IsToldItDoesNotExist_EvenWhenItsModuleKnowsIt(string kind, string id)
    {
        // Arrange
        // The record directory describes every Ticket id, and the provider grants this one; nothing has timers.
        await using var harness = await CreateAsync(["zzz"]);
        harness.Caller.SignIn(_manager);

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = kind, ["recordId"] = id });

        // Assert
        Assert.Equal($"No '{kind}' record with that id has service-level timers. Use the record's own tools to find its id.", result);
        Assert.DoesNotContain("Printer jams", result);
    }

    [Fact]
    public async Task ACallerWithNoPermission_SeesTheTimersOfARecordTheKindDoesNotGrant_WithItsTitleAndLink()
    {
        // Arrange
        await using var harness = await CreateAsync(["a"]);
        harness.Caller.SignIn();
        await harness.AddAsync(NewTimer("t1", "Ticket", "b", -30));

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = "Ticket", ["recordId"] = "b" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var record = json.GetProperty("record");

        Assert.Equal("b", record.GetProperty("id").GetString());
        Assert.Equal("T-b Printer jams", record.GetProperty("title").GetString());
        Assert.Equal("/Admin/tickets/b", record.GetProperty("link").GetString());
        Assert.Equal("breached", Assert.Single(json.GetProperty("timers").EnumerateArray()).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task ActiveOnly_LeavesOutMetAndStoppedTimers()
    {
        // Arrange
        await using var harness = await CreateAsync();
        harness.Caller.SignIn(_manager);
        await harness.AddAsync(
            NewTimer("t1", "Ticket", "a", -200, ServiceLevelTimerState.Cancelled),
            NewTimer("t2", "Ticket", "a", -10));

        // Act
        var result = await harness.InvokeAsync(new GetServiceLevelTimersTool(), new() { ["recordKind"] = "Ticket", ["recordId"] = "a", ["activeOnly"] = true });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("breached", Assert.Single(json.GetProperty("timers").EnumerateArray()).GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData(ServiceLevelTimerState.Completed, false, 0, "met")]
    [InlineData(ServiceLevelTimerState.Completed, true, 0, "metLate")]
    [InlineData(ServiceLevelTimerState.Cancelled, false, 0, "stopped")]
    [InlineData(ServiceLevelTimerState.Paused, false, -30, "paused")]
    [InlineData(ServiceLevelTimerState.Running, false, -1, "breached")]
    [InlineData(ServiceLevelTimerState.Running, false, 10, "atRisk")]
    [InlineData(ServiceLevelTimerState.Running, false, 30, "onTrack")]
    public void TheOutcome_FollowsTheTicketPageBadges(ServiceLevelTimerState state, bool breached, int dueInMinutes, string expected)
    {
        // Arrange
        var timer = NewTimer("t", "Ticket", "a", dueInMinutes, state);
        timer.BreachedUtc = breached ? Now : null;

        // Act
        var outcome = GetServiceLevelTimersTool.Outcome(timer, Now);

        // Assert
        Assert.Equal(expected, outcome);
    }
}
