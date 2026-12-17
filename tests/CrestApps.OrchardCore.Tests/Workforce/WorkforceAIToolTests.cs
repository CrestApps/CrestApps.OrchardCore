using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.AI;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// The Workforce AI tools: who is working and finding cover for a shift, which check no permission or team scope and run
/// for anyone, and the user's own schedule and time off, which need a signed-in user linked to a worker.
/// </summary>
public sealed class WorkforceAIToolTests
{
    private static readonly DateOnly _monday = PlanningKit.Monday;

    [Fact]
    public async Task WhoIsWorking_ListsEveryTeam_EvenForACallerWhoIsNotSignedIn()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var (_, west) = await PublishTwoTeamsAsync(harness);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var everyone = await InvokeAsync<WhoIsWorkingTool>(harness, anonymous, new() { ["at"] = "2026-11-09T12:00" });
        var outsider = await InvokeAsync<WhoIsWorkingTool>(harness, CalendarTestHarness.User("someone"), new() { ["at"] = "2026-11-09T12:00" });
        var westOnly = await InvokeAsync<WhoIsWorkingTool>(harness, anonymous, new() { ["at"] = "2026-11-09T12:00", ["teamName"] = west.Name });

        // Assert
        Assert.Equal(["Ana", "Ben"], Workers(everyone).Order(StringComparer.Ordinal));
        Assert.Equal(["Ana", "Ben"], Workers(outsider).Order(StringComparer.Ordinal));
        Assert.Equal(["Ben"], Workers(westOnly));
    }

    [Fact]
    public async Task MySchedule_ListsTheUsersOwnShifts()
    {
        await using var harness = await CreateAsync();

        await PublishTwoTeamsAsync(harness);

        var result = await InvokeAsync<MyScheduleTool>(harness, CalendarTestHarness.User("user-ana"), new() { ["from"] = "2026-11-09", ["days"] = 3 });
        var shifts = JsonElement.Parse(result).GetProperty("shifts").EnumerateArray().ToArray();

        Assert.Single(shifts);
        Assert.Equal("East", shifts[0].GetProperty("team").GetString());
        Assert.StartsWith("2026-11-09T09:00", shifts[0].GetProperty("start").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MySchedule_SaysNobodyIsSignedIn_WhenTheCallerIsNotSignedIn()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await PublishTwoTeamsAsync(harness);

        // Act
        var result = await InvokeAsync<MyScheduleTool>(harness, new ClaimsPrincipal(new ClaimsIdentity()), new() { ["from"] = "2026-11-09", ["days"] = 3 });

        // Assert
        Assert.Equal(WorkforceAIToolBase.NoSignedInUserMessage, result);
    }

    [Fact]
    public async Task RequestTimeOff_AsksForTheUsersOwnTimeOff()
    {
        await using var harness = await CreateAsync();
        var team = await WorkforceTests.AddTeamAsync(harness, "East", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", team);

        await TimeOffKit.AddTypeAsync(harness, "Jury duty", type => type.RequiresBalance = false);

        var result = await InvokeAsync<RequestTimeOffTool>(harness, CalendarTestHarness.User("user-ana"), new()
        {
            ["typeName"] = "Jury duty",
            ["startDate"] = "2026-11-16",
            ["endDate"] = "2026-11-17",
            ["reason"] = "Summons",
        });
        var requests = await harness.RunAsync(async services => (await services.GetRequiredService<CrestApps.OrchardCore.Workforce.Services.ITimeOffRequestService>().PageAsync(new CrestApps.OrchardCore.Workforce.Services.TimeOffRequestQuery { WorkerId = ana.ItemId }, 0, 10)).Items, commit: false);

        var request = Assert.Single(requests);
        Assert.Equal(new DateOnly(2026, 11, 16), request.StartDate);
        Assert.Contains("Jury duty", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindCover_ListsColleaguesWhoCanTakeTheShift()
    {
        await using var harness = await CreateAsync();
        var region = await WorkforceTests.AddTeamAsync(harness, "Region", TeamKind.Region);
        var team = await WorkforceTests.AddTeamAsync(harness, "East", TeamKind.Team, region.ItemId);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", team);
        var cara = await PlanningKit.AddMemberAsync(harness, "Cara", team);
        var dan = await PlanningKit.AddMemberAsync(harness, "Dan", team);
        var period = await PlanningKit.CreatePeriodAsync(harness, team);

        await PlanningKit.AddDraftAsync(harness, period, ana.ItemId, _monday, new TimeOnly(9, 0), new TimeOnly(17, 0));
        await PlanningKit.AddDraftAsync(harness, period, dan.ItemId, _monday, new TimeOnly(8, 0), new TimeOnly(16, 0));
        await PlanningKit.PublishAsync(harness, period);
        await WorkforceTests.AddWorkerAsync(harness, "Maya", worker =>
        {
            worker.UserId = "maya";
            worker.TeamMemberships.Add(new TeamMembership { TeamId = region.ItemId, Role = TeamMemberRole.Manager });
        });

        var result = await InvokeAsync<FindCoverTool>(harness, CalendarTestHarness.User("maya"), new() { ["workerName"] = "Ana", ["date"] = "2026-11-09" });
        var root = JsonElement.Parse(result);

        Assert.Equal(["Cara"], root.GetProperty("canCover").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.Contains("Dan", root.GetProperty("cannotCover").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
        Assert.NotNull(cara);
    }

    private static async Task<(Team East, Team West)> PublishTwoTeamsAsync(CalendarTestHarness harness)
    {
        var east = await WorkforceTests.AddTeamAsync(harness, "East", TeamKind.Team);
        var west = await WorkforceTests.AddTeamAsync(harness, "West", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", east);
        var ben = await PlanningKit.AddMemberAsync(harness, "Ben", west);

        foreach (var (team, worker) in new[] { (east, ana), (west, ben) })
        {
            var period = await PlanningKit.CreatePeriodAsync(harness, team);

            await PlanningKit.AddDraftAsync(harness, period, worker.ItemId, _monday, new TimeOnly(9, 0), new TimeOnly(17, 0));
            await PlanningKit.PublishAsync(harness, period);
        }

        return (east, west);
    }

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return WorkforceTests.CreateAsync(services =>
        {
            services.AddWorkforceTimeOffCore();
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        });
    }

    private static Task<string> InvokeAsync<TTool>(CalendarTestHarness harness, ClaimsPrincipal user, Dictionary<string, object> arguments)
        where TTool : AIFunction
    {
        return harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            var tool = ActivatorUtilities.CreateInstance<TTool>(services);
            var result = await tool.InvokeAsync(new AIFunctionArguments(arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value))) { Services = services });

            return result?.ToString();
        });
    }

    private static string[] Workers(string result)
    {
        return [.. JsonElement.Parse(result).GetProperty("working").EnumerateArray().Select(item => item.GetProperty("name").GetString())];
    }
}
