using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.AI;
using CrestApps.OrchardCore.Workforce.AI.Access;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// Who may call the workforce administration tools: a manager with the permission of the matching page, for the teams they
/// manage. The caller manages Sales, where Ana works, and not Billing, where Ben works.
/// </summary>
public sealed class WorkforceToolAccessTests
{
    private const string Own = "own";
    private const string Foreign = "foreign";

    private static readonly DateOnly _monday = new(2026, 11, 9);

    private static readonly WorkforceScope _sales = new(false, new HashSet<string>(StringComparer.Ordinal) { "sales" });

    /// <summary>
    /// The tools and the permission each one needs. The ones that need more, or either of two, have their own test.
    /// </summary>
    public static TheoryData<string, string> Permissions => new()
    {
        { ListTimeOffRequestsTool.ToolName, WorkforcePermissions.ApproveTimeOff.Name },
        { RequestTimeOffForWorkerTool.ToolName, WorkforcePermissions.ApproveTimeOff.Name },
        { DecideTimeOffRequestTool.ToolName, WorkforcePermissions.ApproveTimeOff.Name },
        { AdjustTimeOffBalanceTool.ToolName, WorkforcePermissions.AdjustTimeOffBalances.Name },
        { ListTimesheetsTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { GetTimesheetTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { PrepareTimesheetsTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { DecideTimesheetTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { AddTimesheetLineTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { RemoveTimesheetLineTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { DecidePunchCorrectionTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { ListAttendanceExceptionsTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { DecideAttendanceExceptionTool.ToolName, WorkforcePermissions.ApproveTimesheets.Name },
        { GetWorkerTimeClockTool.ToolName, WorkforcePermissions.ManageWorkers.Name },
        { ListShiftSchedulesTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { GetShiftScheduleTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { CreateShiftScheduleTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { SaveDraftShiftTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { DeleteDraftShiftTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { FillShiftScheduleTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { ChangePublishedShiftTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { DeleteShiftScheduleTool.ToolName, WorkforcePermissions.ManageSchedules.Name },
        { PublishShiftScheduleTool.ToolName, WorkforcePermissions.PublishSchedules.Name },
        { ListOpenShiftsTool.ToolName, WorkforcePermissions.ManageOpenShifts.Name },
        { PostOpenShiftTool.ToolName, WorkforcePermissions.ManageOpenShifts.Name },
        { DecideOpenShiftClaimTool.ToolName, WorkforcePermissions.ManageOpenShifts.Name },
        { CancelOpenShiftTool.ToolName, WorkforcePermissions.ManageOpenShifts.Name },
        { ListShiftTradesTool.ToolName, WorkforcePermissions.ApproveShiftTrades.Name },
        { CreateShiftTradeTool.ToolName, WorkforcePermissions.ApproveShiftTrades.Name },
        { DecideShiftTradeTool.ToolName, WorkforcePermissions.ApproveShiftTrades.Name },
        { ListLaborRuleOverridesTool.ToolName, WorkforcePermissions.ManageLaborRules.Name },
        { ListPredictabilityPayTool.ToolName, WorkforcePermissions.ApprovePredictabilityPay.Name },
        { DecidePredictabilityPayTool.ToolName, WorkforcePermissions.ApprovePredictabilityPay.Name },
    };

    /// <summary>
    /// The tools that work on a team and its sub-teams.
    /// </summary>
    public static TheoryData<string> TeamTools => new()
    {
        ListTimeOffRequestsTool.ToolName,
        ListTimesheetsTool.ToolName,
        PrepareTimesheetsTool.ToolName,
        ListAttendanceExceptionsTool.ToolName,
        ListShiftSchedulesTool.ToolName,
        CreateShiftScheduleTool.ToolName,
        ListOpenShiftsTool.ToolName,
        PostOpenShiftTool.ToolName,
        ListShiftTradesTool.ToolName,
        ListLaborRuleOverridesTool.ToolName,
        ListPredictabilityPayTool.ToolName,
        WhoIsWorkingTool.ToolName,
        ExplainViolationsTool.ToolName,
    };

    private static readonly string[] _listsOfOwnTeams =
    [
        ListTimeOffRequestsTool.ToolName,
        ListTimesheetsTool.ToolName,
        ListAttendanceExceptionsTool.ToolName,
        ListShiftSchedulesTool.ToolName,
        ListOpenShiftsTool.ToolName,
        ListShiftTradesTool.ToolName,
        ListLaborRuleOverridesTool.ToolName,
        ListPredictabilityPayTool.ToolName,
    ];

    /// <summary>
    /// The lists that can also be filtered by worker.
    /// </summary>
    public static TheoryData<string> WorkerLists => new()
    {
        ListTimeOffRequestsTool.ToolName,
        ListTimesheetsTool.ToolName,
        ListAttendanceExceptionsTool.ToolName,
        ListShiftTradesTool.ToolName,
        ListPredictabilityPayTool.ToolName,
    };

    /// <summary>
    /// The tools that work on one worker.
    /// </summary>
    public static TheoryData<string> WorkerTools => new()
    {
        GetWorkerTimeOffTool.ToolName,
        RequestTimeOffForWorkerTool.ToolName,
        AdjustTimeOffBalanceTool.ToolName,
        GetWorkerTimeClockTool.ToolName,
        GetTimesheetTool.ToolName,
        CreateShiftTradeTool.ToolName,
    };

    /// <summary>
    /// The tools that work on one record of a team, and the argument that names it.
    /// </summary>
    public static TheoryData<string, string> RecordTools => new()
    {
        { GetTimesheetTool.ToolName, "timesheetId" },
        { SaveTimesheetPunchTool.ToolName, "timesheetId" },
        { RemoveTimesheetPunchTool.ToolName, "timesheetId" },
        { AddTimesheetLineTool.ToolName, "timesheetId" },
        { RemoveTimesheetLineTool.ToolName, "timesheetId" },
        { DecidePunchCorrectionTool.ToolName, "correctionId" },
        { GetShiftScheduleTool.ToolName, "scheduleId" },
        { SaveDraftShiftTool.ToolName, "scheduleId" },
        { DeleteDraftShiftTool.ToolName, "scheduleId" },
        { FillShiftScheduleTool.ToolName, "scheduleId" },
        { PublishShiftScheduleTool.ToolName, "scheduleId" },
        { ChangePublishedShiftTool.ToolName, "scheduleId" },
        { DeleteShiftScheduleTool.ToolName, "scheduleId" },
        { CancelOpenShiftTool.ToolName, "openShiftId" },
        { DecideShiftTradeTool.ToolName, "tradeId" },
    };

    /// <summary>
    /// The tools that decide several records at once, and the argument that lists them.
    /// </summary>
    public static TheoryData<string, string> BulkTools => new()
    {
        { DecideTimeOffRequestTool.ToolName, "requestIds" },
        { DecideTimesheetTool.ToolName, "timesheetIds" },
        { DecideAttendanceExceptionTool.ToolName, "exceptionIds" },
        { DecidePredictabilityPayTool.ToolName, "entryIds" },
    };

    [Theory]
    [MemberData(nameof(Permissions))]
    public async Task ATool_NeedsThePermissionOfItsPage(string toolName, string permissionName)
    {
        // Arrange
        using var holder = CreateServices(permission => permission.Name == permissionName, WorkforceScope.Everything);
        using var other = CreateServices(permission => permission.Name != permissionName, WorkforceScope.Everything);

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(toolName, holder);
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, other);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Theory]
    [InlineData(SaveTimesheetPunchTool.ToolName)]
    [InlineData(RemoveTimesheetPunchTool.ToolName)]
    public async Task ChangingAPunch_NeedsBothPermissions(string toolName)
    {
        // Arrange
        using var both = CreateServices(permission => permission == WorkforcePermissions.ApproveTimesheets || permission == WorkforcePermissions.EditPunches, WorkforceScope.Everything);
        using var approver = CreateServices(permission => permission == WorkforcePermissions.ApproveTimesheets, WorkforceScope.Everything);
        using var editor = CreateServices(permission => permission == WorkforcePermissions.EditPunches, WorkforceScope.Everything);

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(toolName, both)).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, approver)).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, editor)).IsAllowed);
    }

    [Theory]
    [InlineData("ApproveTimeOff", true)]
    [InlineData("AdjustTimeOffBalances", true)]
    [InlineData("ApproveTimesheets", false)]
    public async Task AWorkersTimeOff_OpensWithEitherTimeOffPermission(string permissionName, bool expected)
    {
        // Arrange
        using var services = CreateServices(permission => permission.Name == permissionName, _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetWorkerTimeOffTool.ToolName, services, new() { ["workerId"] = "ana" });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData("Busy week", false, false)]
    [InlineData("Busy week", true, true)]
    public async Task PublishingWithAnOverrideReason_AlsoNeedsThePermissionToOverride(string overrideReason, bool mayOverride, bool expected)
    {
        // Arrange
        using var services = CreateServices(permission => permission == WorkforcePermissions.PublishSchedules || (mayOverride && permission == WorkforcePermissions.OverrideLaborRules), _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(PublishShiftScheduleTool.ToolName, services, new()
        {
            ["scheduleId"] = Own,
            ["overrideReason"] = overrideReason,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(TeamTools))]
    public async Task AToolForATeam_WorksForTheCallersTeams(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["teamName"] = " sales " });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["teamName"] = "Billing" });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["teamName"] = "Nobody" });
        var unnamed = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert: a list without a team is narrowed to the caller's.
        Assert.True(own.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.Equal(_listsOfOwnTeams.Contains(toolName), unnamed.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Theory]
    [MemberData(nameof(TeamTools))]
    public async Task AToolForATeam_WorksWithoutOne_ForWhoeverManagesTheWholeWorkforce(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: WorkforceScope.Everything);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData(PrepareTimesheetsTool.ToolName)]
    [InlineData(ListShiftSchedulesTool.ToolName)]
    [InlineData(ListOpenShiftsTool.ToolName)]
    [InlineData(ListLaborRuleOverridesTool.ToolName)]
    [InlineData(WhoIsWorkingTool.ToolName)]
    public async Task AToolThatReadsNoWorker_IsNotOpenedByNamingOne(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerId"] = "ana" });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(WorkerLists))]
    public async Task AListFilteredByWorker_WorksForTheWorkersOfATeamTheCallerManages(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Ana", ["teamName"] = "Sales" });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Ben", ["teamName"] = "Sales" });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Nobody", ["teamName"] = "Sales" });
        var foreignTeam = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Ana", ["teamName"] = "Billing" });
        var withoutTeam = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Ana" });
        var foreignWithoutTeam = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerName"] = "Ben" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(foreignTeam.IsAllowed);
        Assert.True(withoutTeam.IsAllowed);
        AssertSameRefusal(foreign, missing);
        AssertSameRefusal(foreign, foreignWithoutTeam);
    }

    [Theory]
    [MemberData(nameof(TeamTools))]
    public async Task SomeoneWhoManagesNoTeam_SeesNoList(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: WorkforceScope.None);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(WorkerTools))]
    public async Task AToolForAWorker_WorksForTheCallersWorkers(string toolName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerId"] = "ana" });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerId"] = "ben" });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["workerId"] = "nobody" });
        var unnamed = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert: a list without a team is narrowed to the caller's.
        Assert.True(own.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.Equal(_listsOfOwnTeams.Contains(toolName), unnamed.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Theory]
    [MemberData(nameof(RecordTools))]
    public async Task AToolForARecord_WorksForTheRecordsOfTheCallersTeams(string toolName, string argumentName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = Own });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = Foreign });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = "missing" });
        var unnamed = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert: a list without a team is narrowed to the caller's.
        Assert.True(own.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.Equal(_listsOfOwnTeams.Contains(toolName), unnamed.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Theory]
    [MemberData(nameof(BulkTools))]
    public async Task ADecisionOnSeveralRecords_IsRefusedWhenOneIsNotOfTheCallersTeams(string toolName, string argumentName)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = new[] { Own } });
        var mixed = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = new[] { Own, Foreign } });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argumentName] = new[] { Own, "missing" } });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(mixed.IsAllowed);
        AssertSameRefusal(mixed, missing);
    }

    [Fact]
    public async Task AWorkersTimesheet_OfATeamTheyLeft_IsRefused()
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(GetTimesheetTool.ToolName, services, new() { ["workerId"] = "ana", ["date"] = "2026-11-10" });
        var left = await AIToolAccessTestServices.DecideAsync(GetTimesheetTool.ToolName, services, new() { ["workerId"] = "ana", ["date"] = "2026-11-03" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(left.IsAllowed);
    }

    [Theory]
    [InlineData("ana", null, true)]
    [InlineData("ben", null, false)]
    [InlineData("ben", true, true)]
    public async Task ADraftShift_GoesOnlyToAWorkerTheCallerManages(string workerId, bool? open, bool expected)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveDraftShiftTool.ToolName, services, new()
        {
            ["scheduleId"] = Own,
            ["workerId"] = workerId,
            ["open"] = open,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("Reassign", "ana", true)]
    [InlineData("reassign", "ben", false)]
    [InlineData("Reassign", null, false)]
    [InlineData("Remove", null, true)]
    public async Task APublishedShift_IsReassignedOnlyToAWorkerTheCallerManages(string operation, string workerId, bool expected)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ChangePublishedShiftTool.ToolName, services, new()
        {
            ["scheduleId"] = Own,
            ["operation"] = operation,
            ["workerId"] = workerId,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(Own, "ana", true)]
    [InlineData(Own, "ben", false)]
    [InlineData(Foreign, "ana", false)]
    public async Task AnOpenShift_IsGivenOnlyWithinTheCallersTeams(string openShiftId, string workerId, bool expected)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DecideOpenShiftClaimTool.ToolName, services, new()
        {
            ["openShiftId"] = openShiftId,
            ["decision"] = "Assign",
            ["workerId"] = workerId,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("Accept", "ana", true)]
    [InlineData("accept", "ben", false)]
    [InlineData("Approve", null, true)]
    public async Task ATradeOfferedToAnyone_IsAcceptedOnlyForAWorkerTheCallerManages(string decisionText, string workerId, bool expected)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DecideShiftTradeTool.ToolName, services, new()
        {
            ["tradeId"] = Own,
            ["decision"] = decisionText,
            ["workerId"] = workerId,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task AShiftTrade_IsOfferedOnlyBetweenWorkersTheCallerManages()
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var foreignColleague = await AIToolAccessTestServices.DecideAsync(CreateShiftTradeTool.ToolName, services, new() { ["workerId"] = "ana", ["targetWorkerId"] = "ben" });
        var ownColleague = await AIToolAccessTestServices.DecideAsync(CreateShiftTradeTool.ToolName, services, new() { ["workerId"] = "ana", ["targetWorkerName"] = "Amy" });

        // Assert
        Assert.False(foreignColleague.IsAllowed);
        Assert.True(ownColleague.IsAllowed);
    }

    [Theory]
    [InlineData("Ana", "2026-11-09", true)]
    [InlineData("Ben", "2026-11-09", false)]
    [InlineData("Amy", "2026-11-09", false)]
    [InlineData("Nobody", "2026-11-09", false)]
    [InlineData("Ana", null, false)]
    public async Task FindingCover_WorksForTheWorkersOfTheCallersTeams(string workerName, string date, bool expected)
    {
        // Arrange
        using var services = CreateServices(scope: _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(FindCoverTool.ToolName, services, new()
        {
            ["workerName"] = workerName,
            ["date"] = date,
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task TheTeamOverview_NeedsNoPermission_ForAManagerOfTheTeam()
    {
        // Arrange
        using var services = CreateServices(_ => false, _sales);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(WhoIsWorkingTool.ToolName, services, new() { ["teamName"] = "Sales" });

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task TheTeamOverview_CanBePicked_ByWhoeverManagesATeam(bool managesATeam, bool expected)
    {
        // Arrange
        using var services = CreateServices(_ => false, managesATeam ? _sales : WorkforceScope.None);
        var policy = ActivatorUtilities.CreateInstance<TeamOverviewPolicy>(services);

        // Act
        var canPick = await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test")));

        // Assert
        Assert.Equal(expected, canPick);
    }

    private static void AssertSameRefusal(AIToolAccessDecision first, AIToolAccessDecision second)
    {
        Assert.False(first.IsAllowed);
        Assert.False(second.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(first.Reason));
        Assert.Equal(first.Reason, second.Reason);
    }

    private static ServiceProvider CreateServices(Func<Permission, bool> holds = null, WorkforceScope scope = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => holds?.Invoke(permission) ?? true);

        AddPeople(services, scope ?? _sales);
        AddRecords(services);

        return services.BuildServiceProvider();
    }

    private static void AddPeople(ServiceCollection services, WorkforceScope scope)
    {
        Team[] teams = [new Team { ItemId = "sales", Name = "Sales" }, new Team { ItemId = "billing", Name = "Billing" }];
        StaffMember[] workers = [CreateWorker("ana", "Ana", "sales"), CreateWorker("amy", "Amy", "sales"), CreateWorker("ben", "Ben", "billing")];

        var teamManager = new Mock<ITeamManager>();
        teamManager.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult<IEnumerable<Team>>(teams));
        teamManager.Setup(manager => manager.ListTreeAsync(It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult<IReadOnlyList<(Team Team, int Depth)>>(teams.Select(team => (team, 0)).ToList()));
        teamManager.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(teams.FirstOrDefault(team => team.ItemId == id)));
        teamManager.Setup(manager => manager.GetSubtreeIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal) { id }));

        var staffManager = new Mock<IStaffMemberManager>();
        staffManager.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(workers.FirstOrDefault(worker => worker.ItemId == id)));
        staffManager.Setup(manager => manager.SearchAsync(It.IsAny<StaffQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((StaffQuery query, int _, int _, CancellationToken _) =>
            {
                List<StaffMember> found = workers.Where(worker => worker.DisplayName == query.Search).ToList();

                return Task.FromResult<(int, IReadOnlyList<StaffMember>)>((found.Count, found));
            });
        staffManager.Setup(manager => manager.ListByTeamAsync(It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .Returns((string teamId, DateOnly _, CancellationToken _) =>
                Task.FromResult<IReadOnlyList<StaffMember>>(workers.Where(worker => worker.TeamMemberships.Any(membership => membership.TeamId == teamId)).ToList()));

        // Amy is on the caller's team, but her shift that day is with a team the caller doesn't manage: the tool would
        // offer that team's members.
        var shifts = new Mock<IShiftService>();
        shifts.Setup(service => service.ListWorkerShiftsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns((string workerId, DateTime fromUtc, DateTime _, CancellationToken _) =>
            {
                var shift = new CalendarEvent { EventType = WorkforceConstants.EventTypes.Shift, Source = WorkforceConstants.Source, Start = fromUtc.AddDays(1).AddHours(9) };
                shift.Put(new ShiftData { WorkerId = workerId, TeamId = workerId == "amy" ? "billing" : "sales" });

                return Task.FromResult<IReadOnlyList<CalendarEvent>>([shift]);
            });
        services.AddSingleton(shifts.Object);

        var scopeService = new Mock<IWorkforceScopeService>();
        scopeService.Setup(service => service.GetManagedScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(scope);
        scopeService.Setup(service => service.ManagesWorkerAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<StaffMember>(), It.IsAny<CancellationToken>()))
            .Returns((ClaimsPrincipal _, StaffMember worker, CancellationToken _) => Task.FromResult(worker.TeamMemberships.Any(membership => scope.Covers(membership.TeamId))));

        scopeService.Setup(service => service.CanDecideForWorkerAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        services.AddSingleton(teamManager.Object);
        services.AddSingleton(staffManager.Object);
        services.AddSingleton(scopeService.Object);
    }

    private static void AddRecords(ServiceCollection services)
    {
        var timesheets = new Mock<ITimesheetService>();
        timesheets.Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new Timesheet { ItemId = id, TeamId = teamId } : null));

        // Ana was in Billing the week before.
        IReadOnlyList<Timesheet> anasTimesheets =
        [
            new Timesheet { ItemId = Own, WorkerId = "ana", TeamId = "sales", PeriodStart = _monday, PeriodEnd = _monday.AddDays(6) },
            new Timesheet { ItemId = Foreign, WorkerId = "ana", TeamId = "billing", PeriodStart = _monday.AddDays(-7), PeriodEnd = _monday.AddDays(-1) },
        ];
        timesheets.Setup(service => service.PageAsync(It.IsAny<TimesheetQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult((anasTimesheets.Count, anasTimesheets)));

        var attendance = new Mock<IAttendanceService>();
        attendance.Setup(service => service.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new AttendanceException { ItemId = id, TeamId = teamId } : null));
        attendance.Setup(service => service.ListPendingCorrectionsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult<IReadOnlyList<PunchCorrection>>(
            [
                new PunchCorrection { ItemId = Own, TeamId = TeamOf(Own) },
                new PunchCorrection { ItemId = Foreign, TeamId = TeamOf(Foreign) },
            ]));

        var timeOff = new Mock<ITimeOffRequestService>();
        timeOff.Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new TimeOffRequest { ItemId = id, TeamId = teamId } : null));

        var openShifts = new Mock<IOpenShiftService>();
        openShifts.Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new OpenShift { ItemId = id, TeamId = teamId } : null));

        var trades = new Mock<IShiftTradeService>();
        trades.Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new ShiftTrade { ItemId = id, TeamId = teamId } : null));

        var pay = new Mock<IPredictabilityPayService>();
        pay.Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new PredictabilityPayEntry { ItemId = id, TeamId = teamId } : null));

        var planning = new Mock<ISchedulePlanningService>();
        planning.Setup(service => service.FindPeriodAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => Task.FromResult(TeamOf(id) is { } teamId ? new SchedulePeriod { ItemId = id, TeamId = teamId } : null));

        services.AddSingleton(timesheets.Object);
        services.AddSingleton(attendance.Object);
        services.AddSingleton(timeOff.Object);
        services.AddSingleton(openShifts.Object);
        services.AddSingleton(trades.Object);
        services.AddSingleton(pay.Object);
        services.AddSingleton(planning.Object);
    }

    private static string TeamOf(string id)
        => id switch
        {
            Own => "sales",
            Foreign => "billing",
            _ => null,
        };

    private static StaffMember CreateWorker(string id, string name, string teamId)
        => new()
        {
            ItemId = id,
            DisplayName = name,
            TeamMemberships = [new TeamMembership { TeamId = teamId }],
        };
}
