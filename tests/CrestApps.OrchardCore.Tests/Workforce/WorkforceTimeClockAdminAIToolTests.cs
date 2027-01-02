using CrestApps.OrchardCore.Tests.Agent;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.AI;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// The time clock administration AI tools (batch 42): they do not check permissions or the teams the caller manages,
/// act through the same services as the Timesheets, Attendance and worker time clock pages, and never return a kiosk
/// PIN.
/// </summary>
public sealed class WorkforceTimeClockAdminAIToolTests
{
    private static readonly DateOnly _monday = TimeClockKit.Monday;

    internal static readonly (string Name, bool RequiresApproval)[] NewTools =
    [
        (ListTimesheetsTool.ToolName, false),
        (GetTimesheetTool.ToolName, false),
        (PrepareTimesheetsTool.ToolName, false),
        (DecideTimesheetTool.ToolName, true),
        (SaveTimesheetPunchTool.ToolName, true),
        (RemoveTimesheetPunchTool.ToolName, true),
        (AddTimesheetLineTool.ToolName, true),
        (RemoveTimesheetLineTool.ToolName, true),
        (DecidePunchCorrectionTool.ToolName, true),
        (ListAttendanceExceptionsTool.ToolName, false),
        (DecideAttendanceExceptionTool.ToolName, false),
        (GetWorkerTimeClockTool.ToolName, false),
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
    public async Task TheApprovalCard_NamesTheWorkerTheDayAndTheHours()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);
        await kit.WorkAsync(setup.Ana, _monday, 9, 17);
        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var id = timesheet.ItemId;

        Task<string> SayAsync(string tool, Dictionary<string, object> arguments)
            => WorkforceTimeOffAdminAIToolTests.InvokeAsync(kit.Harness, new ToolCallSentence<WorkforceCallDescriber>(tool), setup.Manager, arguments);

        // Act
        var approve = await SayAsync(DecideTimesheetTool.ToolName, new() { ["timesheetIds"] = new[] { id, "missing" }, ["decision"] = "Approve" });
        var punch = await SayAsync(SaveTimesheetPunchTool.ToolName, new() { ["timesheetId"] = id, ["kind"] = "Out", ["date"] = "2026-11-09", ["time"] = "18:00" });
        var line = await SayAsync(AddTimesheetLineTool.ToolName, new() { ["timesheetId"] = id, ["payCodeId"] = "x", ["date"] = "2026-11-09", ["hours"] = 2.5 });
        var unknown = await SayAsync(DecideTimesheetTool.ToolName, new() { ["timesheetIds"] = new[] { "missing" }, ["decision"] = "Approve" });
        var outPunch = (await PunchesAsync(kit, setup.Ana)).Single(item => item.Kind == TimePunchKind.Out);
        var removePunch = await SayAsync(RemoveTimesheetPunchTool.ToolName, new() { ["timesheetId"] = id, ["punchId"] = outPunch.ItemId });
        var removeLine = await SayAsync(RemoveTimesheetLineTool.ToolName, new() { ["timesheetId"] = id, ["lineId"] = timesheet.Lines[0].Id });
        var noLine = await SayAsync(RemoveTimesheetLineTool.ToolName, new() { ["timesheetId"] = id, ["lineId"] = "missing" });
        kit.Now = TimeClockKit.Local(_monday.AddDays(2), 9);
        var correction = await kit.Harness.RunAsync(services => services.GetRequiredService<IAttendanceService>().RequestCorrectionAsync(setup.Ana, TimePunchKind.Out, TimeClockKit.Local(_monday, 18), "Worked on", TestContext.Current.CancellationToken));
        var correct = await SayAsync(DecidePunchCorrectionTool.ToolName, new() { ["correctionId"] = correction.Value.ItemId, ["decision"] = "Approve" });

        // Assert
        Assert.Equal($"Approve 1 timesheet: Ana ({timesheet.PeriodStart:d} to {timesheet.PeriodEnd:d}, 8 hours).", approve);
        Assert.Equal($"Add a missing punch for Ana: clocked out on {new DateTime(2026, 11, 9, 18, 0, 0):g}. It changes the hours they are paid for.", punch);
        Assert.Equal($"Add 2.5 hours of the pay code 'x' on {new DateOnly(2026, 11, 9):d} to the timesheet of Ana. They are paid for them.", line);
        Assert.Equal("This will be refused: no timesheet has the ids given.", unknown);
        Assert.Equal($"Remove a punch of Ana: clocked out on {new DateTime(2026, 11, 9, 17, 0, 0):g}. It changes the hours they are paid for.", removePunch);
        Assert.Matches($"^Remove 8 hours of the pay code '.+' on {new DateOnly(2026, 11, 9):d} from the timesheet of Ana\\. They are no longer paid for them\\.$", removeLine);
        Assert.Equal("This will be refused: the timesheet has no such line.", noLine);
        Assert.Equal($"Approve the punch Ana asked for: clocked out on {new DateTime(2026, 11, 9, 18, 0, 0):g}. It changes the hours they are paid for.", correct);
    }

    [Fact]
    public async Task ListTimesheets_ListsTheTimesheetsOfEveryTeam_AndRefusesAnUnknownStatus()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ana, _monday, 9, 17);
        await kit.WorkAsync(setup.Ben, _monday, 9, 17);
        await kit.TimesheetAsync(setup.Ana);
        await kit.TimesheetAsync(setup.Ben);

        var result = await InvokeAsync(kit, ListTimesheetsTool.ToolName, setup.Manager, new());
        var invalid = await InvokeAsync(kit, ListTimesheetsTool.ToolName, setup.Manager, new() { ["status"] = "Paid" });
        var items = JsonElement.Parse(result).GetProperty("items").EnumerateArray().ToArray();
        var item = Assert.Single(items, entry => entry.GetProperty("worker").GetString() == "Ana");

        Assert.Equal(2, items.Length);
        Assert.Equal(8m, item.GetProperty("totalHours").GetDecimal());
        Assert.StartsWith("The status must be one of", invalid, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTimesheet_GivesTheDaysPunchesAndTotals_ByWorkerAndDate_AndRefusesAnUnknownId()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ana, _monday, 9, 17);
        await kit.TimesheetAsync(setup.Ana);

        var result = await InvokeAsync(kit, GetTimesheetTool.ToolName, setup.Manager, new() { ["workerName"] = "Ana", ["date"] = "2026-11-10" });
        var missing = await InvokeAsync(kit, GetTimesheetTool.ToolName, setup.Manager, new() { ["timesheetId"] = "missing" });
        var root = JsonElement.Parse(result);
        var day = Assert.Single(root.GetProperty("days").EnumerateArray());

        Assert.Equal("2026-11-09", day.GetProperty("date").GetString());
        Assert.Equal(["In", "Out"], day.GetProperty("punches").EnumerateArray().Select(punch => punch.GetProperty("kind").GetString()));
        Assert.Equal("2026-11-09T09:00", day.GetProperty("punches")[0].GetProperty("time").GetString());
        Assert.Contains(root.GetProperty("totals").EnumerateArray(), total => total.GetProperty("code").GetString() == "REG" && total.GetProperty("hours").GetDecimal() == 8m);
        Assert.Contains(root.GetProperty("payCodes").EnumerateArray(), code => code.GetProperty("code").GetString() == "HOL");
        Assert.Equal("No timesheet has the ID 'missing'.", missing);
    }

    [Fact]
    public async Task PrepareTimesheets_CreatesTheMissingTimesheets_ForAnyTeam()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        kit.Now = TimeClockKit.Local(_monday.AddDays(1), 12);

        var result = await InvokeAsync(kit, PrepareTimesheetsTool.ToolName, setup.Manager, new() { ["date"] = "2026-11-10" });
        var other = await InvokeAsync(kit, PrepareTimesheetsTool.ToolName, setup.Manager, new() { ["teamName"] = "Warehouse" });
        var made = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<ITimesheetService>().PageAsync(new TimesheetQuery { WorkerId = setup.Ana.ItemId }, 0, 10)).Items, commit: false);

        Assert.True(JsonElement.Parse(result).GetProperty("ready").GetInt32() >= 1);
        Assert.Contains(made, timesheet => timesheet.PeriodStart <= new DateOnly(2026, 11, 10) && new DateOnly(2026, 11, 10) <= timesheet.PeriodEnd);
        Assert.True(JsonElement.Parse(other).TryGetProperty("ready", out _));
    }

    [Fact]
    public async Task DecideTimesheet_ApprovesATimesheet_AndRefusesToSendOneBackWithoutAReason()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ana, _monday, 9, 17);

        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var approved = await InvokeAsync(kit, DecideTimesheetTool.ToolName, setup.Manager, new() { ["timesheetIds"] = new[] { timesheet.ItemId }, ["decision"] = "Approve" });
        var noReason = await InvokeAsync(kit, DecideTimesheetTool.ToolName, setup.Manager, new() { ["timesheetIds"] = new[] { timesheet.ItemId }, ["decision"] = "Reject" });
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimesheetService>().FindAsync(timesheet.ItemId), commit: false);

        Assert.Equal(1, JsonElement.Parse(approved).GetProperty("decided").GetInt32());
        Assert.Equal(TimesheetStatus.Approved, stored.Status);
        Assert.StartsWith("Say what the worker must fix", noReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DecideTimesheet_ApprovesATimesheet_ForACallerWithNoPermissionWhoManagesNoTeam()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ben, _monday, 9, 17);

        var timesheet = await kit.TimesheetAsync(setup.Ben);

        // Act
        var result = await InvokeAsync(kit, DecideTimesheetTool.ToolName, CalendarTestHarness.User("someone"), new() { ["timesheetIds"] = new[] { timesheet.ItemId }, ["decision"] = "Approve" });

        // Assert
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimesheetService>().FindAsync(timesheet.ItemId), commit: false);

        Assert.Equal(1, JsonElement.Parse(result).GetProperty("decided").GetInt32());
        Assert.Equal(TimesheetStatus.Approved, stored.Status);
    }

    [Fact]
    public async Task SaveTimesheetPunch_AddsAForgottenClockOut_InTheWorkersTimeZone()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.PunchAtAsync(setup.Ana, TimePunchKind.In, _monday, 9);
        kit.Now = TimeClockKit.Local(_monday.AddDays(1), 9);

        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var result = await InvokeAsync(kit, SaveTimesheetPunchTool.ToolName, setup.Manager, new()
        {
            ["timesheetId"] = timesheet.ItemId,
            ["kind"] = "Out",
            ["date"] = "2026-11-09",
            ["time"] = "17:30",
            ["reason"] = "Forgot to clock out",
        });
        var punches = await PunchesAsync(kit, setup.Ana);
        var after = await kit.TimesheetAsync(setup.Ana);

        Assert.Equal("Added", JsonElement.Parse(result).GetProperty("action").GetString());
        Assert.Contains(punches, punch => punch.Kind == TimePunchKind.Out && punch.Utc == TimeClockKit.Local(_monday, 17, 30) && punch.Reason == "Forgot to clock out");
        Assert.Equal(8.5m, kit.Hours(after, "REG") + kit.Hours(after, "OT"));
    }

    [Fact]
    public async Task SaveTimesheetPunch_RefusesToCorrectAPunchOfAnotherWorker()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);
        var otherPunch = await kit.PunchAtAsync(setup.Cara, TimePunchKind.In, _monday, 9);

        await kit.PunchAtAsync(setup.Ana, TimePunchKind.In, _monday, 9);

        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var result = await InvokeAsync(kit, SaveTimesheetPunchTool.ToolName, setup.Manager, new()
        {
            ["timesheetId"] = timesheet.ItemId,
            ["punchId"] = otherPunch.ItemId,
            ["kind"] = "In",
            ["date"] = "2026-11-09",
            ["time"] = "08:00",
            ["reason"] = "Wrong time",
        });

        Assert.StartsWith("The timesheet's worker has no punch with the ID", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemoveTimesheetPunch_RemovesAPunch_AndNeedsAReason()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ana, _monday, 9, 17);

        var punches = await PunchesAsync(kit, setup.Ana);
        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var outPunch = punches.Single(punch => punch.Kind == TimePunchKind.Out);
        var noReason = await InvokeAsync(kit, RemoveTimesheetPunchTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["punchId"] = outPunch.ItemId });
        var result = await InvokeAsync(kit, RemoveTimesheetPunchTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["punchId"] = outPunch.ItemId, ["reason"] = "Punched by mistake" });
        var after = await PunchesAsync(kit, setup.Ana);

        Assert.StartsWith("Say why the punch is removed", noReason, StringComparison.Ordinal);
        Assert.Equal(outPunch.ItemId, JsonElement.Parse(result).GetProperty("removedPunchId").GetString());
        Assert.DoesNotContain(after, punch => punch.Kind == TimePunchKind.Out);
    }

    [Fact]
    public async Task TimesheetLines_AreAddedAndRemoved_AndAnUnknownLineIsRefused()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Ana, _monday, 9, 17);

        var timesheet = await kit.TimesheetAsync(setup.Ana);
        var added = await InvokeAsync(kit, AddTimesheetLineTool.ToolName, setup.Manager, new()
        {
            ["timesheetId"] = timesheet.ItemId,
            ["date"] = "2026-11-10",
            ["payCodeId"] = kit.Codes["HOL"].ItemId,
            ["hours"] = 4,
            ["note"] = "Holiday cover",
        });
        var lineId = JsonElement.Parse(added).GetProperty("lineId").GetString();
        var withLine = await kit.TimesheetAsync(setup.Ana);
        var unknown = await InvokeAsync(kit, RemoveTimesheetLineTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["lineId"] = "missing" });
        var removed = await InvokeAsync(kit, RemoveTimesheetLineTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["lineId"] = lineId });
        var withoutLine = await kit.TimesheetAsync(setup.Ana);

        Assert.False(string.IsNullOrEmpty(lineId));
        Assert.Equal(4m, kit.Hours(withLine, "HOL"));
        Assert.StartsWith("The line wasn't removed", unknown, StringComparison.Ordinal);
        Assert.Equal(lineId, JsonElement.Parse(removed).GetProperty("removedLineId").GetString());
        Assert.Equal(0m, kit.Hours(withoutLine, "HOL"));
    }

    [Fact]
    public async Task DecidePunchCorrection_ApprovesAWorkersCorrection_AndRefusesAnUnknownOne()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.PunchAtAsync(setup.Ana, TimePunchKind.In, _monday, 9);
        kit.Now = TimeClockKit.Local(_monday.AddDays(2), 9);

        var correction = await kit.Harness.RunAsync(services => services.GetRequiredService<IAttendanceService>().RequestCorrectionAsync(setup.Ana, TimePunchKind.Out, TimeClockKit.Local(_monday, 17), "Forgot to clock out."));
        var unknown = await InvokeAsync(kit, DecidePunchCorrectionTool.ToolName, setup.Manager, new() { ["correctionId"] = "missing", ["decision"] = "Approve" });
        var result = await InvokeAsync(kit, DecidePunchCorrectionTool.ToolName, setup.Manager, new() { ["correctionId"] = correction.Value.ItemId, ["decision"] = "Approve" });
        var after = await kit.TimesheetAsync(setup.Ana);

        Assert.StartsWith("No waiting punch correction", unknown, StringComparison.Ordinal);
        Assert.Equal("Approve", JsonElement.Parse(result).GetProperty("decision").GetString());
        Assert.Equal(8m, kit.Hours(after, "REG"));
    }

    [Fact]
    public async Task AttendanceExceptions_AreListedWithPoints_AndExcused()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.PunchAtAsync(setup.Ana, TimePunchKind.In, _monday, 9);
        kit.Now = TimeClockKit.Local(_monday.AddDays(2), 9);
        await kit.TimesheetAsync(setup.Ana);

        var listed = await InvokeAsync(kit, ListAttendanceExceptionsTool.ToolName, setup.Manager, new());
        var item = Assert.Single(JsonElement.Parse(listed).GetProperty("items").EnumerateArray());
        var unknownKind = await InvokeAsync(kit, ListAttendanceExceptionsTool.ToolName, setup.Manager, new() { ["kind"] = "Sleepy" });
        var unknownId = await InvokeAsync(kit, DecideAttendanceExceptionTool.ToolName, setup.Manager, new() { ["exceptionIds"] = new[] { "missing" }, ["decision"] = "Confirm" });
        var excused = await InvokeAsync(kit, DecideAttendanceExceptionTool.ToolName, setup.Manager, new() { ["exceptionIds"] = new[] { item.GetProperty("id").GetString() }, ["decision"] = "Excuse", ["note"] = "Doctor" });
        var open = await kit.ExceptionsAsync(setup.Ana);

        Assert.Equal("MissedPunch", item.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Number, item.GetProperty("workerPoints").ValueKind);
        Assert.StartsWith("The kind must be one of", unknownKind, StringComparison.Ordinal);
        Assert.False(JsonElement.Parse(unknownId).GetProperty("results")[0].GetProperty("changed").GetBoolean());
        Assert.Equal(1, JsonElement.Parse(excused).GetProperty("decided").GetInt32());
        Assert.Equal(AttendanceExceptionStatus.Excused, Assert.Single(open).Status);
    }

    [Fact]
    public async Task AManager_ReadsTheirOwnTimesheet_ButDoesNotDecideOrChangeIt()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Maya, _monday, 9, 17);

        var timesheet = await kit.TimesheetAsync(setup.Maya);
        var punch = (await PunchesAsync(kit, setup.Maya))[0];
        var read = await InvokeAsync(kit, GetTimesheetTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId });
        var decided = new List<string>();

        foreach (var decision in new[] { "Approve", "Reject", "Reopen" })
        {
            var result = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecideTimesheetTool.ToolName, setup.Manager, new() { ["timesheetIds"] = new[] { timesheet.ItemId }, ["decision"] = decision, ["reason"] = "Wrong hours" });

            decided.Add(result);
        }

        var line = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, AddTimesheetLineTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["date"] = "2026-11-10", ["payCodeId"] = kit.Codes["HOL"].ItemId, ["hours"] = 8 });
        var removedLine = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, RemoveTimesheetLineTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["lineId"] = "any" });
        var saved = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, SaveTimesheetPunchTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["punchId"] = punch.ItemId, ["kind"] = "In", ["date"] = "2026-11-09", ["time"] = "07:00", ["reason"] = "Earlier" });
        var removedPunch = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, RemoveTimesheetPunchTool.ToolName, setup.Manager, new() { ["timesheetId"] = timesheet.ItemId, ["punchId"] = punch.ItemId, ["reason"] = "Mistake" });
        var after = await kit.TimesheetAsync(setup.Maya);

        Assert.Equal(timesheet.ItemId, JsonElement.Parse(read).GetProperty("id").GetString());
        Assert.All(decided.Concat([line, removedLine, saved, removedPunch]), result => Assert.Equal(WorkforceAdminTools.OwnRecord, result));
        Assert.Equal(timesheet.Status, after.Status);
        Assert.Equal(8m, kit.Hours(after, "REG"));
        Assert.Equal(0m, kit.Hours(after, "HOL"));
    }

    [Fact]
    public async Task AManagerWhoMayApproveTheirOwnRecords_DecidesTheirOwnTimesheet()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Maya, _monday, 9, 17);

        var timesheet = await kit.TimesheetAsync(setup.Maya);
        var manager = CalendarTestHarness.User("maya", WorkforcePermissions.ApproveTimesheets.Name, WorkforcePermissions.ApproveOwnRecords.Name);
        var arguments = new Dictionary<string, object> { ["timesheetIds"] = new[] { timesheet.ItemId }, ["decision"] = "Approve" };
        var refusal = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecideTimesheetTool.ToolName, manager, arguments);
        var result = await InvokeAsync(kit, DecideTimesheetTool.ToolName, manager, arguments);

        Assert.Null(refusal);
        Assert.Equal(1, JsonElement.Parse(result).GetProperty("decided").GetInt32());
    }

    [Fact]
    public async Task ADecisionOnSeveralTimesheets_WithTheManagersOwnAmongThem_IsRefused_AndNamesTheOneToLeaveOut()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.WorkAsync(setup.Maya, _monday, 9, 17);
        await kit.WorkAsync(setup.Ana, _monday, 9, 17);

        var own = await kit.TimesheetAsync(setup.Maya);
        var anas = await kit.TimesheetAsync(setup.Ana);
        var mixed = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecideTimesheetTool.ToolName, setup.Manager, new() { ["timesheetIds"] = new[] { own.ItemId, anas.ItemId }, ["decision"] = "Approve" });
        var others = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecideTimesheetTool.ToolName, setup.Manager, new() { ["timesheetIds"] = new[] { anas.ItemId }, ["decision"] = "Approve" });

        Assert.StartsWith("Nothing was decided", mixed, StringComparison.Ordinal);
        Assert.Contains(own.ItemId, mixed, StringComparison.Ordinal);
        Assert.DoesNotContain(anas.ItemId, mixed, StringComparison.Ordinal);
        Assert.Null(others);
    }

    [Fact]
    public async Task AManager_DoesNotDecideTheirOwnPunchCorrectionOrAttendanceException()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);

        await kit.PunchAtAsync(setup.Maya, TimePunchKind.In, _monday, 9);
        kit.Now = TimeClockKit.Local(_monday.AddDays(2), 9);
        await kit.TimesheetAsync(setup.Maya);

        var correction = await kit.Harness.RunAsync(services => services.GetRequiredService<IAttendanceService>().RequestCorrectionAsync(setup.Maya, TimePunchKind.Out, TimeClockKit.Local(_monday, 17), "Forgot to clock out."));
        var exception = Assert.Single(await kit.ExceptionsAsync(setup.Maya));
        var corrected = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecidePunchCorrectionTool.ToolName, setup.Manager, new() { ["correctionId"] = correction.Value.ItemId, ["decision"] = "Approve" });
        var excused = await WorkforceTimeOffAdminAIToolTests.RefusalAsync(kit.Harness, DecideAttendanceExceptionTool.ToolName, setup.Manager, new() { ["exceptionIds"] = new[] { exception.ItemId }, ["decision"] = "Excuse" });

        Assert.Equal(WorkforceAdminTools.OwnRecord, corrected);
        Assert.Equal(WorkforceAdminTools.OwnRecord, excused);
        Assert.Equal(AttendanceExceptionStatus.Open, Assert.Single(await kit.ExceptionsAsync(setup.Maya)).Status);
    }

    [Fact]
    public async Task GetWorkerTimeClock_SaysWhetherThereIsAPin_WithoutReturningIt()
    {
        await using var kit = await CreateAsync();
        var setup = await SetUpAsync(kit);
        var set = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeClockService>().SetPinAsync(setup.Ana, "2468"));
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(setup.Ana.ItemId).AsTask(), commit: false);

        var result = await InvokeAsync(kit, GetWorkerTimeClockTool.ToolName, setup.Manager, new() { ["workerId"] = setup.Ana.ItemId });
        var missing = await InvokeAsync(kit, GetWorkerTimeClockTool.ToolName, setup.Manager, new() { ["workerId"] = "missing" });
        var root = JsonElement.Parse(result);

        Assert.True(set.Succeeded, string.Join(" ", set.Errors));
        Assert.True(root.GetProperty("hasPin").GetBoolean());
        Assert.Equal(kit.Policy.Name, root.GetProperty("policy").GetProperty("name").GetString());
        Assert.DoesNotContain("2468", result, StringComparison.Ordinal);
        Assert.True(stored.TryGet<StaffBadge>(out var badge));
        Assert.DoesNotContain(badge.PinHash, result, StringComparison.Ordinal);
        Assert.Contains("No worker has the ID", missing, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName)
    {
        var tools = WorkforceTimeOffAdminAIToolTests.GetTools(typeof(TimeClockAdminAIToolsStartup));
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
    public void NewStartup_RegistersTwelveToolsWithSixApprovals_OnTheTimeClockFeature_AndNoDroppedTool()
    {
        var tools = WorkforceTimeOffAdminAIToolTests.GetTools(typeof(TimeClockAdminAIToolsStartup));
        var required = typeof(TimeClockAdminAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = typeof(TimeClockAdminAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        Assert.Equal(12, tools.Count);

        // The tools that change the hours a worker is paid for ask first, as deciding a timesheet does.
        Assert.Equal(
            [AddTimesheetLineTool.ToolName, DecidePunchCorrectionTool.ToolName, DecideTimesheetTool.ToolName, RemoveTimesheetLineTool.ToolName, RemoveTimesheetPunchTool.ToolName, SaveTimesheetPunchTool.ToolName],
            tools.Values.Where(tool => tool.RequiresApproval).Select(tool => tool.Name).Order(StringComparer.Ordinal));
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(WorkforceConstants.Features.TimeClock, feature.FeatureName);
        Assert.Empty(tools.Keys.Intersect(["lockPayPeriod", "runPayrollExport", "listPayrollExports", "setWorkerTimeClockPin", "renewTimeClockKioskAddress", "saveWorkerPayRate", "removeWorkerPayRate"]));
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            ListTimesheetsTool.ToolName => new ListTimesheetsTool(),
            GetTimesheetTool.ToolName => new GetTimesheetTool(),
            PrepareTimesheetsTool.ToolName => new PrepareTimesheetsTool(),
            DecideTimesheetTool.ToolName => new DecideTimesheetTool(),
            SaveTimesheetPunchTool.ToolName => new SaveTimesheetPunchTool(),
            RemoveTimesheetPunchTool.ToolName => new RemoveTimesheetPunchTool(),
            AddTimesheetLineTool.ToolName => new AddTimesheetLineTool(),
            RemoveTimesheetLineTool.ToolName => new RemoveTimesheetLineTool(),
            DecidePunchCorrectionTool.ToolName => new DecidePunchCorrectionTool(),
            ListAttendanceExceptionsTool.ToolName => new ListAttendanceExceptionsTool(),
            DecideAttendanceExceptionTool.ToolName => new DecideAttendanceExceptionTool(),
            GetWorkerTimeClockTool.ToolName => new GetWorkerTimeClockTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static Task<string> InvokeAsync(TimeClockKit kit, string toolName, ClaimsPrincipal user, Dictionary<string, object> arguments)
        => WorkforceTimeOffAdminAIToolTests.InvokeAsync(kit.Harness, Create(toolName), user, arguments);

    private static async Task<TimeClockKit> CreateAsync()
    {
        TimeClockKit kit = null;

        kit = await TimeClockKit.CreateAsync(services =>
        {
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddSingleton<IUserAccessor, UserAccessor>();
            services.AddSingleton(WorkforceTimeOffAdminAIToolTests.LocalClock(() => kit?.Now ?? CalendarTestHarness.Now));
            services.AddScoped<TimesheetViews>();
            services.AddSingleton(Mock.Of<ITimeOffRequestService>());
        });

        return kit;
    }

    private static Task<IReadOnlyList<TimePunch>> PunchesAsync(TimeClockKit kit, StaffMember worker)
        => kit.Harness.RunAsync(services => services.GetRequiredService<ITimeClockService>().ListAsync(worker.ItemId, TimeClockKit.Local(_monday, 0), TimeClockKit.Local(_monday.AddDays(7), 0)), commit: false);

    private static async Task<Setup> SetUpAsync(TimeClockKit kit)
    {
        var team = await kit.AddTeamAsync("Front desk");
        var warehouse = await WorkforceTests.AddTeamAsync(kit.Harness, "Warehouse", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(kit.Harness, "Ana", team, worker => worker.EmployeeNumber = "4410");
        var cara = await PlanningKit.AddMemberAsync(kit.Harness, "Cara", team);
        var ben = await PlanningKit.AddMemberAsync(kit.Harness, "Ben", warehouse);

        // Ben's team has the same time clock policy, so he has timesheets too, in a team the manager doesn't manage.
        await PlanningKit.UpdateTeamAsync(kit.Harness, warehouse, stored => stored.GetWorkforceSettings().TimeClockPolicyId = kit.Policy.ItemId);
        var maya = await WorkforceTests.AddWorkerAsync(kit.Harness, "Maya", worker =>
        {
            worker.UserId = "maya";
            worker.TeamMemberships.Add(new TeamMembership { TeamId = team.ItemId, Role = TeamMemberRole.Manager });
        });

        var manager = CalendarTestHarness.User(
            "maya",
            WorkforcePermissions.ApproveTimesheets.Name,
            WorkforcePermissions.EditPunches.Name,
            WorkforcePermissions.ManageWorkers.Name);

        return new Setup(team, ana, ben, cara, maya, manager);
    }

    private sealed record Setup(Team Team, StaffMember Ana, StaffMember Ben, StaffMember Cara, StaffMember Maya, ClaimsPrincipal Manager);
}
