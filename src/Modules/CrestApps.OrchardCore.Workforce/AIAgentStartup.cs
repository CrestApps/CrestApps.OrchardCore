using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce;

/// <summary>
/// Adds the Workforce Scheduling, Workforce Requests, Time and Attendance and My Work agents while the Workforce and AI
/// features are on. The schedule, open shift and shift trade tools join when Shift Planning is on, the time-off tools when
/// Time Off is on, the labor rule tools when Labor Rules is on, the timesheet tools when Time Clock is on, the worker's
/// own open shift tools when the My Work Portal is on too, and the Time Tracker, Payroll and record tools when their
/// features are on.
/// </summary>
[Feature(WorkforceConstants.Features.Workforce)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that works with the shift schedules of the teams the user manages.
    /// </summary>
    public const string WorkforceSchedulingAgentName = "workforce-scheduling-agent";

    /// <summary>
    /// The name of the agent that works with time-off requests and shift trades.
    /// </summary>
    public const string WorkforceRequestsAgentName = "workforce-requests-agent";

    /// <summary>
    /// The name of the agent that works with timesheets, punches, attendance and tracked time.
    /// </summary>
    public const string TimeAndAttendanceAgentName = "time-and-attendance-agent";

    /// <summary>
    /// The name of the agent that works with a staff member's own time clock, schedule, time off, open shifts and pay.
    /// </summary>
    public const string MyWorkAgentName = "my-work-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(WorkforceSchedulingAgentName, agent =>
        {
            agent.DisplayText = S["Workforce scheduling agent"];
            agent.Description = S["Works with the shift schedules of the teams the user manages: lists and reads schedule periods, starts draft schedules, adds, changes and removes draft shifts, fills a draft from rotations, another period or the auto-scheduler, checks it against the labor rules, publishes it, changes published shifts and deletes drafts. It also says who is working, finds cover for a shift, lists labor rule overrides, and posts, gives out and cancels open shifts. Hand it any job about rosters, shift schedules, shifts, cover or open shifts. Pass the team and worker names, the dates, the shift times and the reasons the user gave."];
            agent.Instructions = """
                You work with the shift schedules of the teams the user manages.
                - Find the schedule period with listShiftSchedules and read it with getShiftSchedule before you change it.
                - Build the draft with saveDraftShift, deleteDraftShift and fillShiftSchedule; workers see nothing until publishShiftSchedule.
                - Run workforceExplainViolations before publishShiftSchedule, and give an override reason only when the job states one.
                - Once a schedule is published, change or remove its shifts only with changePublishedShift; the worker is notified and a late change can owe predictability pay.
                - workforceFindCover only finds who can take a shift; give the shift to them with changePublishedShift.
                - For shift templates, rotations, coverage requirements, activity codes and labor rule sets, use listRecords and getRecord with the record kind (shiftTemplate, rotation, coverageRequirement, activityCode, laborRuleSet); listRecords with no kind lists the kinds. They are read-only here.
                """;

            agent.AddTools(
                "listShiftSchedules",
                "getShiftSchedule",
                "createShiftSchedule",
                "saveDraftShift",
                "deleteDraftShift",
                "fillShiftSchedule",
                "workforceExplainViolations",
                "listLaborRuleOverrides",
                "publishShiftSchedule",
                "changePublishedShift",
                "deleteShiftSchedule",
                "workforceWhoIsWorking",
                "workforceFindCover",
                "listOpenShifts",
                "postOpenShift",
                "decideOpenShiftClaim",
                "cancelOpenShift",
                "listRecords",
                "getRecord");
        });

        services.AddAIAgent(WorkforceRequestsAgentName, agent =>
        {
            agent.DisplayText = S["Workforce requests agent"];
            agent.Description = S["Works with the time-off requests and shift trades of the teams the user manages: lists the requests and approves, declines or cancels them, asks for time off for a worker, reads a worker's time-off balances and ledger, adjusts a balance, assigns or removes time-off policies, and lists, offers and decides shift trades and giveaways. Hand it any job about the team's vacation, sick days or other time off, time-off balances and policies, or shift swaps and giveaways. Pass the worker and team names, the dates, the time-off type or policy, the hours and the reasons the user gave."];
            agent.Instructions = """
                You work with time off and shift trades for the teams the user manages.
                - Find a request with listTimeOffRequests and check the worker's balance with getWorkerTimeOff before you decide it with decideTimeOffRequest; approving books the days and handles the worker's shifts.
                - To ask for time off for a worker, call requestTimeOffForWorker with checkOnly first when the job leaves the days, the balance or the shifts open. A request that is pending still needs a decision; decide it only when the job says so.
                - Use workforceFindCover for a shift an approved request leaves open. Find a schedule period with listShiftSchedules and read it with getShiftSchedule.
                - adjustTimeOffBalance writes to the ledger and can't be edited afterwards, only offset by another adjustment, so use it only with the amount, date and note the job gives.
                - To offer a shift with createShiftTrade, leave out the shift id first to get the worker's shifts with their ids. Find a trade with listShiftTrades before you decide it with decideShiftTrade.
                - For time-off types, policies, allotments and blackout dates, use listRecords and getRecord with the record kind (timeOffType, timeOffPolicy, timeOffAllotment, blackoutPeriod); listRecords with no kind lists the kinds. They are read-only here; assign a policy to a worker with assignTimeOffPolicy.
                """;

            agent.AddTools(
                "listTimeOffRequests",
                "requestTimeOffForWorker",
                "decideTimeOffRequest",
                "getWorkerTimeOff",
                "adjustTimeOffBalance",
                "assignTimeOffPolicy",
                "listShiftTrades",
                "createShiftTrade",
                "decideShiftTrade",
                "listShiftSchedules",
                "getShiftSchedule",
                "workforceFindCover",
                "listRecords",
                "getRecord");
        });

        services.AddAIAgent(TimeAndAttendanceAgentName, agent =>
        {
            agent.DisplayText = S["Time and attendance agent"];
            agent.Description = S["Works with timesheets, punches, attendance and tracked time: lists, prepares and reads timesheets, approves them, sends them back or reopens them, adds, corrects and removes punches and manual lines, decides punch corrections, confirms or excuses attendance exceptions such as late, absent or missed punches, reads a worker's time clock setup, and approves or waives predictability pay. It also lists, totals, adds, changes and deletes Time Tracker entries, and compares a pay run with the one before it. Hand it any job about timesheets, punches, clock-ins, attendance, hours worked or what changed in a pay run. Pass the worker and team names, the pay period or dates, the times and the reasons the user gave."];
            agent.Instructions = """
                You work with timesheets, punches, attendance and tracked time.
                - Find a timesheet with listTimesheets and read it with getTimesheet before you change its punches or lines. A worker's name is enough for both: don't ask for the team, and look the sheet up before you ask anything. When a pay period has no timesheets yet, create them with prepareTimesheets.
                - Give every punch and time entry change the reason the job states. saveTimesheetPunch and removeTimesheetPunch change the hours the worker is paid for.
                - Time clock punches live on timesheets; Time Tracker entries are kept apart and are read and changed with listTimeEntries, saveTimeEntry and deleteTimeEntry. Use getTimeTotals for "how many hours did someone work".
                - Find attendance exceptions with listAttendanceExceptions and predictability pay with listPredictabilityPay before you decide them; a predictability pay decision can't be undone.
                - Use payrollPayRunChanges to explain what changed in a pay run. No tool locks a pay period, exports payroll or changes pay rates.
                """;

            agent.AddTools(
                "listTimesheets",
                "getTimesheet",
                "prepareTimesheets",
                "decideTimesheet",
                "saveTimesheetPunch",
                "removeTimesheetPunch",
                "addTimesheetLine",
                "removeTimesheetLine",
                "decidePunchCorrection",
                "listAttendanceExceptions",
                "decideAttendanceException",
                "getWorkerTimeClock",
                "listPredictabilityPay",
                "decidePredictabilityPay",
                "listTimeEntries",
                "getTimeTotals",
                "saveTimeEntry",
                "deleteTimeEntry",
                "payrollPayRunChanges");
        });

        services.AddAIAgent(MyWorkAgentName, agent =>
        {
            agent.DisplayText = S["My work agent"];

            // It serves only the signed-in person's own data, so every signed-in user keeps it; each of its tools is still
            // offered and checked for the caller.
            agent.Callers = AIToolCallers.SignedInUsers;
            agent.Description = S["Works with the signed-in staff member's own work: clocks them in or out or onto a break and says whether they are clocked in, lists their own shifts, gives their time-off balances and asks for time off for them, lists the open shifts they can pick up and claims one or withdraws a claim, and explains their own pay statement. Hand it any job a person asks about their own time clock, schedule, time off, open shifts or pay. Pass the dates, the time-off type, the shift and the pay statement number the user gave."];
            agent.Instructions = """
                You work with the signed-in person's own time clock, shifts, time off and pay; your tools never act for anyone else.
                - Check getMyTimeStatus before clockMyTime, so you clock in, switch stage or clock out as the person meant.
                - Check workforceTimeOffBalance before workforceRequestTimeOff, and ask only for the type and days the job gives.
                - Find the shift with listMyOpenShifts before claimOpenShift. With first come, first served the shift is theirs at once; otherwise a manager decides.
                - payrollMyPayStatement explains the latest pay statement unless the job names one by number.
                """;

            agent.AddTools(
                "clockMyTime",
                "getMyTimeStatus",
                "workforceMySchedule",
                "workforceTimeOffBalance",
                "workforceRequestTimeOff",
                "listMyOpenShifts",
                "claimOpenShift",
                "payrollMyPayStatement");
        });
    }
}
