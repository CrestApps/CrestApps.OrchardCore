using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.AI;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// The time-off administration AI tools (batch 41): they do not check permissions or the teams the caller manages, so
/// they also run for a caller who is not signed in or holds no permission, and they act through the same services as
/// the admin pages.
/// </summary>
public sealed class WorkforceTimeOffAdminAIToolTests
{
    private static readonly DateOnly _tuesday = PlanningKit.Monday.AddDays(1);

    internal static readonly (string Name, bool RequiresApproval)[] NewTools =
    [
        (ListTimeOffRequestsTool.ToolName, false),
        (RequestTimeOffForWorkerTool.ToolName, false),
        (DecideTimeOffRequestTool.ToolName, true),
        (GetWorkerTimeOffTool.ToolName, false),
        (AdjustTimeOffBalanceTool.ToolName, true),
        (AssignTimeOffPolicyTool.ToolName, false),
    ];

    public static TheoryData<string> ToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var (name, _) in NewTools)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Fact]
    public async Task ListTimeOffRequests_ListsTheWaitingRequestsOfEveryTeam_AndFiltersByTeam()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);

        await TimeOffKit.SubmitAsync(harness, setup.Ana, setup.Vacation, _tuesday);
        await TimeOffKit.SubmitAsync(harness, setup.Ben, setup.Vacation, _tuesday);

        var result = await InvokeAsync(harness, ListTimeOffRequestsTool.ToolName, manager, new());
        var west = await InvokeAsync(harness, ListTimeOffRequestsTool.ToolName, manager, new() { ["teamName"] = "West" });
        var root = JsonElement.Parse(result);
        var item = Assert.Single(JsonElement.Parse(west).GetProperty("items").EnumerateArray());

        Assert.Equal(2, root.GetProperty("total").GetInt32());
        Assert.Equal("Ben", item.GetProperty("worker").GetString());
        Assert.Equal("Pending", item.GetProperty("status").GetString());
        Assert.Equal("2026-11-10", item.GetProperty("startDate").GetString());
    }

    [Fact]
    public async Task ListTimeOffRequests_RunsForACallerWhoIsNotSignedIn()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);

        await TimeOffKit.SubmitAsync(harness, setup.Ana, setup.Vacation, _tuesday);

        // Act
        var result = await InvokeAsync(harness, ListTimeOffRequestsTool.ToolName, new ClaimsPrincipal(new ClaimsIdentity()), new());

        // Assert
        var item = Assert.Single(JsonElement.Parse(result).GetProperty("items").EnumerateArray());

        Assert.Equal("Ana", item.GetProperty("worker").GetString());
    }

    [Fact]
    public async Task RequestTimeOffForWorker_ChecksFirst_ThenAsksOnce()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);
        var arguments = new Dictionary<string, object> { ["workerName"] = "Ana", ["typeName"] = "vacation", ["startDate"] = "2026-11-10", ["endDate"] = "2026-11-11", ["reason"] = "Flu" };

        // Act
        var check = JsonElement.Parse(await InvokeAsync(harness, RequestTimeOffForWorkerTool.ToolName, manager, new(arguments) { ["checkOnly"] = true }));
        var afterCheck = JsonElement.Parse(await InvokeAsync(harness, ListTimeOffRequestsTool.ToolName, manager, new()));
        var asked = JsonElement.Parse(await InvokeAsync(harness, RequestTimeOffForWorkerTool.ToolName, manager, arguments));
        var again = await InvokeAsync(harness, RequestTimeOffForWorkerTool.ToolName, manager, arguments);

        // Assert
        var request = await TimeOffKit.FindAsync(harness, asked.GetProperty("id").GetString());

        Assert.False(check.GetProperty("asked").GetBoolean());
        Assert.Equal(2, check.GetProperty("days").GetArrayLength());
        Assert.Equal(request.Amount, check.GetProperty("amount").GetDecimal());
        Assert.Equal("Pending", check.GetProperty("outcome").GetString());
        Assert.Equal(0, afterCheck.GetProperty("total").GetInt32());
        Assert.Equal("Pending", asked.GetProperty("status").GetString());
        Assert.Equal(setup.Ana.ItemId, request.WorkerId);
        Assert.Equal("Flu", request.Reason);
        Assert.Equal(_tuesday, request.StartDate);
        Assert.StartsWith("The time off wasn't asked for:", again, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("typeName", "Holiday", "There is no time-off type called 'Holiday'")]
    [InlineData("startDate", "next Monday", "Give the first day as yyyy-MM-dd")]
    [InlineData("endDate", "Friday", "Give the last day as yyyy-MM-dd")]
    [InlineData("startTime", "1pm", "For part of a day, give both startTime and endTime")]
    [InlineData("startTime", "13:00", "For part of a day, give both startTime and endTime")]
    [InlineData("checkOnly", "maybe", "checkOnly is true or false")]
    public async Task RequestTimeOffForWorker_RefusesWhatItCannotRead(string name, string value, string expected)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);

        // Act
        var result = await InvokeAsync(harness, RequestTimeOffForWorkerTool.ToolName, manager, new() { ["workerName"] = "Ana", ["typeName"] = "Vacation", ["startDate"] = "2026-11-10", [name] = value });
        var list = JsonElement.Parse(await InvokeAsync(harness, ListTimeOffRequestsTool.ToolName, manager, new()));

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal(0, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task DecideTimeOffRequest_ApprovesARequest_AndReportsAnUnknownOne()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);
        var submitted = await TimeOffKit.SubmitAsync(harness, setup.Ana, setup.Vacation, _tuesday);

        var result = await InvokeAsync(harness, DecideTimeOffRequestTool.ToolName, manager, new()
        {
            ["requestIds"] = new[] { submitted.Value.ItemId, "missing" },
            ["decision"] = "Approve",
            ["note"] = "Enjoy",
        });
        var stored = await TimeOffKit.FindAsync(harness, submitted.Value.ItemId);
        var results = JsonElement.Parse(result).GetProperty("results").EnumerateArray().ToArray();

        Assert.Equal(TimeOffRequestStatus.Approved, stored.Status);
        Assert.True(results[0].GetProperty("changed").GetBoolean());
        Assert.False(results[1].GetProperty("changed").GetBoolean());
        Assert.Equal(1, JsonElement.Parse(result).GetProperty("decided").GetInt32());
    }

    [Theory]
    [InlineData(DecideTimeOffRequestTool.ToolName, "requestIds", "This will be refused: at most 20 requests are decided at a time.")]
    [InlineData(DecideTimesheetTool.ToolName, "timesheetIds", "This will be refused: at most 20 timesheets are decided at a time.")]
    public async Task TheApprovalCard_NamesNobody_WhenTheListIsTooLongToHaveItsTeamsChecked(string tool, string argument, string expected)
    {
        // Arrange: the request is another team's, behind twenty that don't exist.
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var submitted = await TimeOffKit.SubmitAsync(harness, setup.Ben, setup.Vacation, _tuesday);
        string[] ids = [.. Enumerable.Range(0, 20).Select(number => "missing-" + number), submitted.Value.ItemId];

        // Act
        var card = await InvokeAsync(harness, new ToolCallSentence<WorkforceCallDescriber>(tool), CalendarTestHarness.User("someone"), new() { [argument] = ids, ["decision"] = "Approve" });

        // Assert
        Assert.Equal(expected, card);
    }

    [Fact]
    public async Task DecideTimeOffRequest_DecidesForACallerWithNoPermissionWhoManagesNoTeam()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var submitted = await TimeOffKit.SubmitAsync(harness, setup.Ben, setup.Vacation, _tuesday);
        var caller = CalendarTestHarness.User("someone");

        // Act
        var result = await InvokeAsync(harness, DecideTimeOffRequestTool.ToolName, caller, new() { ["requestIds"] = new[] { submitted.Value.ItemId }, ["decision"] = "Approve", ["note"] = "Enjoy" });

        // Assert
        Assert.Equal(1, JsonElement.Parse(result).GetProperty("decided").GetInt32());
        Assert.Equal(TimeOffRequestStatus.Approved, (await TimeOffKit.FindAsync(harness, submitted.Value.ItemId)).Status);
    }

    [Fact]
    public async Task GetWorkerTimeOff_GivesTheBalancesAndLedger_AndRefusesAnUnknownWorker()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);

        var result = await InvokeAsync(harness, GetWorkerTimeOffTool.ToolName, manager, new() { ["workerName"] = "Ana", ["date"] = "2026-11-02" });
        var missing = await InvokeAsync(harness, GetWorkerTimeOffTool.ToolName, manager, new() { ["workerId"] = "missing" });
        var root = JsonElement.Parse(result);
        var balance = Assert.Single(root.GetProperty("balances").EnumerateArray());

        Assert.Equal("Vacation", balance.GetProperty("policy").GetString());
        Assert.Equal(40m, balance.GetProperty("earned").GetDecimal());
        Assert.Equal(1, root.GetProperty("ledger").GetProperty("total").GetInt32());
        Assert.Contains("No worker has the ID", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AdjustTimeOffBalance_WritesTheLedgerOnce_WhenTheCallIsRetried()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);
        var arguments = new Dictionary<string, object>
        {
            ["workerId"] = setup.Ana.ItemId,
            ["policy"] = "Vacation",
            ["amount"] = 16,
            ["effectiveDate"] = "2026-11-02",
            ["note"] = "Worked the holiday",
        };

        var card = await InvokeAsync(harness, new ToolCallSentence<WorkforceCallDescriber>(AdjustTimeOffBalanceTool.ToolName), manager, arguments);
        var first = await InvokeAsync(harness, AdjustTimeOffBalanceTool.ToolName, manager, arguments);
        var retried = await InvokeAsync(harness, AdjustTimeOffBalanceTool.ToolName, manager, arguments);
        var ledger = await TimeOffKit.LedgerAsync(harness, setup.Ana, setup.Policy);

        Assert.Equal(JsonElement.Parse(first).GetProperty("ledgerEntryId").GetString(), JsonElement.Parse(retried).GetProperty("ledgerEntryId").GetString());
        Assert.Equal(2, ledger.Count);
        Assert.Equal(56m, ledger.Sum(entry => entry.Amount));
        Assert.Equal("Add 16 hours to the balance 'Vacation' of Ana.", card);

        arguments["kind"] = "Payout";

        Assert.Equal("Take 16 hours from the balance 'Vacation' of Ana, as time off that was paid out.", await InvokeAsync(harness, new ToolCallSentence<WorkforceCallDescriber>(AdjustTimeOffBalanceTool.ToolName), manager, arguments));
    }

    [Fact]
    public async Task AdjustTimeOffBalance_RefusesAnUnknownPolicy()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);

        var result = await InvokeAsync(harness, AdjustTimeOffBalanceTool.ToolName, manager, new() { ["workerId"] = setup.Ana.ItemId, ["policy"] = "Sabbatical", ["amount"] = 8, ["note"] = "Gift" });

        Assert.Contains("No time-off policy is called 'Sabbatical'", result, StringComparison.Ordinal);
        Assert.Single(await TimeOffKit.LedgerAsync(harness, setup.Ana, setup.Policy));
    }

    [Fact]
    public async Task AssignTimeOffPolicy_AssignsThePolicyToTheWorkerAlone_AndTakesItAway()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var manager = await AddManagerAsync(harness, setup.East);

        var assigned = await InvokeAsync(harness, AssignTimeOffPolicyTool.ToolName, manager, new() { ["workerId"] = setup.Ana.ItemId, ["policy"] = "Vacation", ["action"] = "Assign", ["effectiveFrom"] = "2026-12-01" });
        var afterAssign = await PolicyAsync(harness, setup.Policy.ItemId);
        var unassigned = await InvokeAsync(harness, AssignTimeOffPolicyTool.ToolName, manager, new() { ["workerId"] = setup.Ana.ItemId, ["policy"] = "Vacation", ["action"] = "Unassign" });
        var afterUnassign = await PolicyAsync(harness, setup.Policy.ItemId);
        var invalid = await InvokeAsync(harness, AssignTimeOffPolicyTool.ToolName, manager, new() { ["workerId"] = setup.Ana.ItemId, ["policy"] = "Vacation", ["action"] = "Swap" });

        var assignment = Assert.Single(afterAssign.Assignments, item => item.WorkerId == setup.Ana.ItemId);
        Assert.Equal(new DateOnly(2026, 12, 1), assignment.EffectiveFrom);
        Assert.Equal("2026-12-01", JsonElement.Parse(assigned).GetProperty("effectiveFrom").GetString());
        Assert.Equal(1, JsonElement.Parse(unassigned).GetProperty("removedAssignments").GetInt32());
        Assert.DoesNotContain(afterUnassign.Assignments, item => item.WorkerId == setup.Ana.ItemId);
        Assert.Contains(afterUnassign.Assignments, item => item.TeamId == setup.East.ItemId);
        Assert.Equal("The action must be Assign or Unassign.", invalid);
    }

    [Fact]
    public async Task AManager_CancelsTheirOwnRequest_ButDoesNotDecideIt_NorChangeTheirOwnBalanceOrPolicy()
    {
        await using var harness = await CreateAsync();
        var setup = await SetUpAsync(harness);
        var maya = await PlanningKit.AddMemberAsync(harness, "Maya", setup.East, worker => worker.TeamMemberships[0].Role = TeamMemberRole.Manager);
        var manager = CalendarTestHarness.User(maya.UserId, WorkforcePermissions.ApproveTimeOff.Name, WorkforcePermissions.AdjustTimeOffBalances.Name, WorkforcePermissions.ManageTimeOffPolicies.Name);

        await TimeOffKit.OpenBalanceAsync(harness, maya, setup.Policy, 40);

        var submitted = await TimeOffKit.SubmitAsync(harness, maya, setup.Vacation, _tuesday);
        var approved = await RefusalAsync(harness, DecideTimeOffRequestTool.ToolName, manager, new() { ["requestIds"] = new[] { submitted.Value.ItemId }, ["decision"] = "Approve" });
        var declined = await RefusalAsync(harness, DecideTimeOffRequestTool.ToolName, manager, new() { ["requestIds"] = new[] { submitted.Value.ItemId }, ["decision"] = "Decline" });
        var adjusted = await RefusalAsync(harness, AdjustTimeOffBalanceTool.ToolName, manager, new() { ["workerId"] = maya.ItemId, ["policy"] = "Vacation", ["amount"] = 80, ["note"] = "Bonus" });
        var assigned = await RefusalAsync(harness, AssignTimeOffPolicyTool.ToolName, manager, new() { ["workerId"] = maya.ItemId, ["policy"] = "Vacation", ["action"] = "Assign" });
        var pending = (await TimeOffKit.FindAsync(harness, submitted.Value.ItemId)).Status;
        var cancel = new Dictionary<string, object> { ["requestIds"] = new[] { submitted.Value.ItemId }, ["decision"] = "Cancel" };
        var cancelRefusal = await RefusalAsync(harness, DecideTimeOffRequestTool.ToolName, manager, cancel);
        var canceled = await InvokeAsync(harness, DecideTimeOffRequestTool.ToolName, manager, cancel);

        Assert.All(new[] { approved, declined }, result => Assert.Equal(WorkforceAdminTools.OwnRecord, result));
        Assert.Equal(WorkforceAdminTools.OwnRecord, adjusted);
        Assert.Equal(WorkforceAdminTools.OwnRecord, assigned);
        Assert.Null(cancelRefusal);
        Assert.Equal(TimeOffRequestStatus.Pending, pending);
        Assert.DoesNotContain((await PolicyAsync(harness, setup.Policy.ItemId)).Assignments, item => item.WorkerId == maya.ItemId);
        Assert.Equal(1, JsonElement.Parse(canceled).GetProperty("decided").GetInt32());
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName)
    {
        var tools = GetTools(typeof(TimeOffAdminAIToolsStartup));
        var requiresApproval = NewTools.Single(tool => tool.Name == toolName).RequiresApproval;

        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Workforce", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.False(string.IsNullOrWhiteSpace(Create(toolName).Description));
        Assert.Equal(toolName, Create(toolName).Name);
    }

    [Fact]
    public void NewStartup_RegistersSixTools_OnTheTimeOffFeature_AndLeavesTheExistingToolsAlone()
    {
        var tools = GetTools(typeof(TimeOffAdminAIToolsStartup));
        var existing = GetTools(typeof(TimeOffAIToolsStartup));
        var required = typeof(TimeOffAdminAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = typeof(TimeOffAdminAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        Assert.Equal(6, tools.Count);
        Assert.Equal(2, tools.Values.Count(tool => tool.RequiresApproval));
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(WorkforceConstants.Features.TimeOff, feature.FeatureName);
        Assert.Equal([RequestTimeOffTool.ToolName, TimeOffBalanceTool.ToolName], existing.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(tools.Keys.Intersect(existing.Keys));
    }

    internal static AIFunction Create(string toolName)
        => toolName switch
        {
            ListTimeOffRequestsTool.ToolName => new ListTimeOffRequestsTool(),
            DecideTimeOffRequestTool.ToolName => new DecideTimeOffRequestTool(),
            GetWorkerTimeOffTool.ToolName => new GetWorkerTimeOffTool(),
            AdjustTimeOffBalanceTool.ToolName => new AdjustTimeOffBalanceTool(),
            AssignTimeOffPolicyTool.ToolName => new AssignTimeOffPolicyTool(),
            RequestTimeOffForWorkerTool.ToolName => new RequestTimeOffForWorkerTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    internal static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(startupType));
        var startup = (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    internal static ILocalClock LocalClock(Func<DateTime> utcNow)
    {
        var localClock = new Mock<ILocalClock>();

        localClock.Setup(clock => clock.GetLocalNowAsync()).ReturnsAsync(() => new DateTimeOffset(utcNow(), TimeSpan.Zero));
        localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

        return localClock.Object;
    }

    internal static Task<string> InvokeAsync(CalendarTestHarness harness, AIFunction tool, ClaimsPrincipal user, Dictionary<string, object> arguments)
    {
        return harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            var result = await tool.InvokeAsync(new AIFunctionArguments(arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value))) { Services = services });

            return result?.ToString();
        });
    }

    private static Task<string> InvokeAsync(CalendarTestHarness harness, string toolName, ClaimsPrincipal user, Dictionary<string, object> arguments)
        => InvokeAsync(harness, Create(toolName), user, arguments);

    /// <summary>
    /// Runs the access rule a tool declares, as the gate does before a call, and returns why it refuses.
    /// </summary>
    internal static Task<string> RefusalAsync(CalendarTestHarness harness, string toolName, ClaimsPrincipal user, Dictionary<string, object> arguments)
    {
        return harness.RunAsync(
            async services =>
            {
                services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

                var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);

                return decision.IsAllowed ? null : decision.Reason ?? "Refused.";
            },
            commit: false);
    }

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return TimeOffKit.CreateAsync(services =>
        {
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddSingleton<IUserAccessor, UserAccessor>();
            services.AddSingleton(LocalClock(() => CalendarTestHarness.Now));
        });
    }

    private static async Task<ClaimsPrincipal> AddManagerAsync(CalendarTestHarness harness, Team team)
    {
        await WorkforceTests.AddWorkerAsync(harness, "Maya", worker =>
        {
            worker.UserId = "maya";
            worker.TeamMemberships.Add(new TeamMembership { TeamId = team.ItemId, Role = TeamMemberRole.Manager });
        });

        return CalendarTestHarness.User(
            "maya",
            WorkforcePermissions.ApproveTimeOff.Name,
            WorkforcePermissions.AdjustTimeOffBalances.Name,
            WorkforcePermissions.ManageTimeOffPolicies.Name);
    }

    private static Task<TimeOffPolicy> PolicyAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(async services => await services.GetRequiredService<ITimeOffPolicyManager>().FindByIdAsync(id), commit: false);

    private static async Task<Setup> SetUpAsync(CalendarTestHarness harness)
    {
        var east = await WorkforceTests.AddTeamAsync(harness, "East", TeamKind.Team);
        var west = await WorkforceTests.AddTeamAsync(harness, "West", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", east);
        var ben = await PlanningKit.AddMemberAsync(harness, "Ben", west);
        var vacation = await TimeOffKit.AddTypeAsync(harness, "Vacation");
        var policy = await TimeOffKit.AddPolicyAsync(harness, vacation, east, policy => policy.Assignments.Add(new TimeOffPolicyAssignment { TeamId = west.ItemId }));

        await TimeOffKit.OpenBalanceAsync(harness, ana, policy, 40);
        await TimeOffKit.OpenBalanceAsync(harness, ben, policy, 40);

        return new Setup(east, west, ana, ben, vacation, policy);
    }

    private sealed record Setup(Team East, Team West, StaffMember Ana, StaffMember Ben, TimeOffType Vacation, TimeOffPolicy Policy);

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
