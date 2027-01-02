using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using System.Globalization;

namespace CrestApps.OrchardCore.Workforce.AI;

/// <summary>
/// Says whose time off or hours a call decides or changes, before a person allows it.
/// </summary>
internal sealed class WorkforceCallDescriber : IAIToolCallDescriber
{
    private readonly IStaffMemberManager _workers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkforceCallDescriber"/> class.
    /// </summary>
    /// <param name="workers">The staff members.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkforceCallDescriber(
        IStaffMemberManager workers,
        IStringLocalizer<WorkforceCallDescriber> stringLocalizer)
    {
        _workers = workers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        // The access rule let the caller manage the team of every request and timesheet the call names.
        => toolName switch
        {
            DecideTimeOffRequestTool.ToolName => await DescribeTimeOffAsync(arguments, cancellationToken),
            DecideTimesheetTool.ToolName => await DescribeTimesheetsAsync(arguments, cancellationToken),
            SaveTimesheetPunchTool.ToolName => await DescribePunchAsync(arguments, cancellationToken),
            AddTimesheetLineTool.ToolName => await DescribeLineAsync(arguments, cancellationToken),
            RemoveTimesheetLineTool.ToolName => await DescribeLineRemovalAsync(arguments, cancellationToken),
            RemoveTimesheetPunchTool.ToolName => await DescribePunchRemovalAsync(arguments, cancellationToken),
            DecidePunchCorrectionTool.ToolName => await DescribeCorrectionAsync(arguments, cancellationToken),
            AdjustTimeOffBalanceTool.ToolName => await DescribeBalanceAsync(arguments, cancellationToken),
            _ => null,
        };

    private async Task<string> DescribeTimeOffAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // Time off and the time clock are separate features, so each is asked for only by its own tools.
        var requests = arguments.Services.GetRequiredService<ITimeOffRequestService>();
        var ids = WorkforceAdminTools.ReadList(arguments, "requestIds");
        var asked = new List<string>();

        // The access rule only looks at the teams of a list the tool takes, so a longer one names nobody.
        if (ids.Count > WorkforceAdminTools.MaxBulk)
        {
            return S["This will be refused: at most {0} requests are decided at a time.", WorkforceAdminTools.MaxBulk];
        }

        foreach (var id in ids)
        {
            if (await requests.FindAsync(id, cancellationToken) is { } request)
            {
                asked.Add(S["{0} ({1} to {2})", await NameOfAsync(request.WorkerId, cancellationToken), Day(request.StartDate), Day(request.EndDate)]);
            }
        }

        if (asked.Count == 0)
        {
            return S["This will be refused: no time-off request has the ids given."];
        }

        var people = AIToolCallText.Names(asked);

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => S.Plural(asked.Count, "Approve 1 time-off request: {1}. Shifts on those days follow the rule of the team.", "Approve {0} time-off requests: {1}. Shifts on those days follow the rule of the team.", people).Value,
            "decline" => S.Plural(asked.Count, "Decline 1 time-off request: {1}. The worker is told.", "Decline {0} time-off requests: {1}. The workers are told.", people).Value,
            "cancel" => S.Plural(asked.Count, "Cancel 1 time-off request: {1}. Days that were booked are given back.", "Cancel {0} time-off requests: {1}. Days that were booked are given back.", people).Value,
            _ => null,
        };
    }

    private async Task<string> DescribeTimesheetsAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var ids = WorkforceAdminTools.ReadList(arguments, "timesheetIds");
        var asked = new List<string>();

        if (ids.Count > WorkforceAdminTools.MaxBulk)
        {
            return S["This will be refused: at most {0} timesheets are decided at a time.", WorkforceAdminTools.MaxBulk];
        }

        var timesheets = arguments.Services.GetRequiredService<ITimesheetService>();

        foreach (var id in ids)
        {
            if (await timesheets.FindAsync(id, cancellationToken) is { } timesheet)
            {
                asked.Add(S["{0} ({1} to {2}, {3} hours)", await NameOfAsync(timesheet.WorkerId, cancellationToken), Day(timesheet.PeriodStart), Day(timesheet.PeriodEnd), Hours(timesheet.TotalHours)]);
            }
        }

        if (asked.Count == 0)
        {
            return S["This will be refused: no timesheet has the ids given."];
        }

        var people = AIToolCallText.Names(asked);

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => S.Plural(asked.Count, "Approve 1 timesheet: {1}.", "Approve {0} timesheets: {1}.", people).Value,
            "reject" => S.Plural(asked.Count, "Send 1 timesheet back to be corrected: {1}.", "Send {0} timesheets back to be corrected: {1}.", people).Value,
            "reopen" => S.Plural(asked.Count, "Open 1 approved timesheet again: {1}.", "Open {0} approved timesheets again: {1}.", people).Value,
            _ => null,
        };
    }

    private async Task<string> DescribePunchAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "timesheetId"), cancellationToken);

        if (timesheet is null)
        {
            return S["This will be refused: the timesheet was not found."];
        }

        if (!WorkforceAdminTools.TryReadEnum<TimePunchKind>(arguments, "kind", out var kind) ||
            WorkforceAdminTools.ReadDate(arguments, "date") is not { } date ||
            WorkforceAdminTools.ReadTime(arguments, "time") is not { } time)
        {
            return null;
        }

        var worker = await NameOfAsync(timesheet.WorkerId, cancellationToken);
        var at = date.ToDateTime(time).ToString("g", CultureInfo.CurrentCulture);

        if (WorkforceAdminTools.Read(arguments, "punchId") is not { } punchId)
        {
            return S["Add a missing punch for {0}: {1} on {2}. It changes the hours they are paid for.", worker, NameOf(kind), at];
        }

        if (await arguments.Services.GetRequiredService<ITimeClockService>().FindAsync(punchId, cancellationToken) is not { } punch || punch.WorkerId != timesheet.WorkerId)
        {
            return S["This will be refused: {0} has no punch with the id '{1}'.", worker, punchId];
        }

        var zone = await TimeClockAdminTools.ZoneOfAsync(arguments.Services, timesheet, cancellationToken);
        var before = CalendarTime.ToLocal(punch.Utc, zone).ToString("g", CultureInfo.CurrentCulture);

        return S["Correct a punch of {0} from {1} on {2} to {3} on {4}. It changes the hours they are paid for.", worker, NameOf(punch.Kind), before, NameOf(kind), at];
    }

    private async Task<string> DescribeLineAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "timesheetId"), cancellationToken);

        if (timesheet is null)
        {
            return S["This will be refused: the timesheet was not found."];
        }

        if (WorkforceAdminTools.ReadDate(arguments, "date") is not { } date || WorkforceAdminTools.ReadDecimal(arguments, "hours") is not { } hours)
        {
            return null;
        }

        var payCodeId = WorkforceAdminTools.Read(arguments, "payCodeId");
        var payCode = payCodeId is not null && arguments.Services.GetService<IPayCodeManager>() is { } payCodes ? await payCodes.FindByIdAsync(payCodeId, cancellationToken) : null;

        return S["Add {0} hours of the pay code '{1}' on {2} to the timesheet of {3}. They are paid for them.", Hours(hours), payCode?.Name ?? payCodeId, Day(date), await NameOfAsync(timesheet.WorkerId, cancellationToken)];
    }

    private async Task<string> DescribeLineRemovalAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "timesheetId"), cancellationToken);
        var lineId = WorkforceAdminTools.Read(arguments, "lineId");

        if (timesheet?.Lines.FirstOrDefault(line => line.Id == lineId) is not { } line)
        {
            return S["This will be refused: the timesheet has no such line."];
        }

        var payCode = line.PayCodeId is not null && arguments.Services.GetService<IPayCodeManager>() is { } payCodes ? await payCodes.FindByIdAsync(line.PayCodeId, cancellationToken) : null;

        return S["Remove {0} hours of the pay code '{1}' on {2} from the timesheet of {3}. They are no longer paid for them.", Hours(line.Hours), payCode?.Name ?? line.PayCodeId, Day(line.Date), await NameOfAsync(timesheet.WorkerId, cancellationToken)];
    }

    private async Task<string> DescribePunchRemovalAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (timesheet, _) = await TimeClockAdminTools.FindTimesheetAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "timesheetId"), cancellationToken);
        var punchId = WorkforceAdminTools.Read(arguments, "punchId");

        if (timesheet is null || punchId is null ||
            await arguments.Services.GetRequiredService<ITimeClockService>().FindAsync(punchId, cancellationToken) is not { } punch ||
            punch.WorkerId != timesheet.WorkerId)
        {
            return S["This will be refused: the worker of the timesheet has no such punch."];
        }

        var zone = await TimeClockAdminTools.ZoneOfAsync(arguments.Services, timesheet, cancellationToken);

        return S["Remove a punch of {0}: {1} on {2}. It changes the hours they are paid for.", await NameOfAsync(timesheet.WorkerId, cancellationToken), NameOf(punch.Kind), CalendarTime.ToLocal(punch.Utc, zone).ToString("g", CultureInfo.CurrentCulture)];
    }

    private async Task<string> DescribeCorrectionAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var correctionId = WorkforceAdminTools.Read(arguments, "correctionId");
        var waiting = await arguments.Services.GetRequiredService<IAttendanceService>().ListPendingCorrectionsAsync(null, null, cancellationToken);

        if (waiting.FirstOrDefault(item => item.ItemId == correctionId) is not { } correction)
        {
            return S["This will be refused: no punch correction that waits has the id given."];
        }

        var (team, _) = await ShiftScheduleToolSupport.FindTeamAsync(arguments.Services, correction.TeamId, cancellationToken);
        var zone = await ShiftScheduleToolSupport.TimeZoneAsync(arguments.Services, team);
        var worker = await NameOfAsync(correction.WorkerId, cancellationToken);
        var at = CalendarTime.ToLocal(correction.Utc, zone).ToString("g", CultureInfo.CurrentCulture);

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => S["Approve the punch {0} asked for: {1} on {2}. It changes the hours they are paid for.", worker, NameOf(correction.Kind), at],
            "decline" => S["Decline the punch {0} asked for: {1} on {2}.", worker, NameOf(correction.Kind), at],
            _ => null,
        };
    }

    private async Task<string> DescribeBalanceAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(arguments.Services, arguments, cancellationToken);

        if (worker is null || WorkforceAdminTools.ReadDecimal(arguments, "amount") is not { } amount || amount == 0)
        {
            return null;
        }

        var asked = WorkforceAdminTools.Read(arguments, "policy");
        var policies = await arguments.Services.GetRequiredService<ITimeOffPolicyManager>().GetAllAsync(cancellationToken);
        var policy = policies.FirstOrDefault(item => item.ItemId == asked) ?? policies.FirstOrDefault(item => WorkforceNames.Normalize(item.Name) == WorkforceNames.Normalize(asked));

        if (policy is null)
        {
            return S["This will be refused: no time-off policy is called '{0}'.", asked];
        }

        var type = string.IsNullOrEmpty(policy.TypeId) ? null : await arguments.Services.GetRequiredService<ITimeOffTypeManager>().FindByIdAsync(policy.TypeId, cancellationToken);
        var size = type?.Unit == TimeOffUnit.Days ? S["{0} days", Hours(Math.Abs(amount))].Value : S["{0} hours", Hours(Math.Abs(amount))].Value;

        // A payout is taken away, whatever the sign of its amount.
        var isPayout = WorkforceAdminTools.TryReadEnum<TimeOffLedgerKind>(arguments, "kind", out var kind) && kind == TimeOffLedgerKind.Payout;

        if (isPayout)
        {
            return S["Take {0} from the balance '{1}' of {2}, as time off that was paid out.", size, policy.Name, worker.DisplayName];
        }

        return amount > 0
            ? S["Add {0} to the balance '{1}' of {2}.", size, policy.Name, worker.DisplayName]
            : S["Take {0} from the balance '{1}' of {2}.", size, policy.Name, worker.DisplayName];
    }

    private async Task<string> NameOfAsync(string workerId, CancellationToken cancellationToken)
        => (await _workers.FindByIdAsync(workerId, cancellationToken))?.DisplayName ?? workerId;

    private string NameOf(TimePunchKind kind)
        => kind switch
        {
            TimePunchKind.In => S["clocked in"],
            TimePunchKind.Out => S["clocked out"],
            TimePunchKind.MealStart => S["meal started"],
            TimePunchKind.MealEnd => S["meal ended"],
            TimePunchKind.BreakStart => S["break started"],
            TimePunchKind.BreakEnd => S["break ended"],
            TimePunchKind.ActivityChange => S["activity changed"],
            TimePunchKind.JobStart => S["job started"],
            TimePunchKind.JobEnd => S["job ended"],
            _ => kind.ToString(),
        };

    private static string Day(DateOnly day)
        => day.ToString("d", CultureInfo.CurrentCulture);

    private static string Hours(decimal hours)
        => hours.ToString("0.##", CultureInfo.CurrentCulture);
}
