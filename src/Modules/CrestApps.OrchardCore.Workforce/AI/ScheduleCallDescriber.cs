using System.Globalization;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.AI;

/// <summary>
/// Says whose shift, which schedule or which trade a call changes, before a person allows it.
/// </summary>
internal sealed class ScheduleCallDescriber : IAIToolCallDescriber
{
    private readonly IStaffMemberManager _workers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleCallDescriber"/> class.
    /// </summary>
    /// <param name="workers">The staff members.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ScheduleCallDescriber(
        IStaffMemberManager workers,
        IStringLocalizer<ScheduleCallDescriber> stringLocalizer)
    {
        _workers = workers;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        // The access rule let the caller manage the team of every schedule, shift, trade and worker the call names.
        => toolName switch
        {
            PublishShiftScheduleTool.ToolName => await DescribePublishAsync(arguments, cancellationToken),
            ChangePublishedShiftTool.ToolName => await DescribeChangeAsync(arguments, cancellationToken),
            DeleteShiftScheduleTool.ToolName => await DescribeDeleteAsync(arguments, cancellationToken),
            DecidePredictabilityPayTool.ToolName => await DescribePredictabilityPayAsync(arguments, cancellationToken),
            PostOpenShiftTool.ToolName => await DescribePostAsync(arguments, cancellationToken),
            DecideOpenShiftClaimTool.ToolName => await DescribeClaimAsync(arguments, cancellationToken),
            CreateShiftTradeTool.ToolName => await DescribeOfferAsync(arguments, cancellationToken),
            DecideShiftTradeTool.ToolName => await DescribeTradeAsync(arguments, cancellationToken),
            _ => null,
        };

    private async Task<string> DescribePublishAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (period, team, _) = await ShiftScheduleToolSupport.FindPeriodAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "scheduleId"), cancellationToken);

        if (period is null)
        {
            return S["This will be refused: the schedule was not found."];
        }

        var planning = arguments.Services.GetRequiredService<ISchedulePlanningService>();
        var problems = await planning.CheckPublishAsync(period.ItemId, cancellationToken);

        if (problems.Any(problem => problem.Enforcement == LaborRuleEnforcement.Block))
        {
            return S["This will be refused: a labor rule blocks the schedule of {0} from {1} to {2}.", team.Name, Day(period.StartDate), Day(period.EndDate)];
        }

        var overridden = problems.Count(problem => problem.Enforcement == LaborRuleEnforcement.RequireOverride);

        if (overridden > 0 && WorkforceAdminTools.Read(arguments, "overrideReason") is null)
        {
            return S["This will be refused: the schedule of {0} breaks labor rules, and no reason to publish it anyway is given.", team.Name];
        }

        var shifts = await planning.ListDraftShiftsAsync(period.PrimaryScenarioId, cancellationToken);
        var open = shifts.Count(shift => string.IsNullOrEmpty(shift.WorkerId));
        var sentence = S.Plural(
            shifts.Count,
            "Publish the schedule of {1} from {2} to {3} with 1 shift ({4} open). The workers are told.",
            "Publish the schedule of {1} from {2} to {3} with {0} shifts ({4} open). The workers are told.",
            team.Name,
            Day(period.StartDate),
            Day(period.EndDate),
            open).Value;

        return overridden == 0
            ? sentence
            : sentence + " " + S.Plural(overridden, "It breaks 1 labor rule, which is recorded with your reason.", "It breaks labor rules {0} times, which is recorded with your reason.").Value;
    }

    private async Task<string> DescribeChangeAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (period, team, _) = await ShiftScheduleToolSupport.FindPeriodAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "scheduleId"), cancellationToken);
        var draft = period is null ? null : await ShiftScheduleToolSupport.FindDraftAsync(arguments.Services, period, WorkforceAdminTools.Read(arguments, "shiftId"), cancellationToken);

        if (await ShiftScheduleToolSupport.FindPublishedAsync(arguments.Services, draft, cancellationToken) is not { } published)
        {
            return S["This will be refused: the shift is not on the published schedule."];
        }

        var zone = await ShiftScheduleToolSupport.TimeZoneAsync(arguments.Services, team);
        var worker = await NameOfAsync(published.Data.WorkerId, cancellationToken);
        var shift = Span(published.Event.StartUtc, published.Event.EndUtc, zone);

        switch (WorkforceAdminTools.Read(arguments, "operation")?.ToLowerInvariant())
        {
            case "changetimes":
                return PlanningInput.TryParseTime(WorkforceAdminTools.Read(arguments, "start"), out var start) && PlanningInput.TryParseTime(WorkforceAdminTools.Read(arguments, "end"), out var end)
                    ? S["Move the shift of {0} on {1} to {2} to {3}. They are told, and a late change can add predictability pay.", worker, shift, Time(start), Time(end)]
                    : null;

            case "reassign":
                var (other, _) = await WorkforceAdminTools.FindWorkerAsync(arguments.Services, arguments, cancellationToken);

                return other is null
                    ? null
                    : S["Give the shift of {0} on {1} to {2}. Both are told, and a late change can add predictability pay.", worker, shift, other.DisplayName];

            case "remove":
                return S["Take the shift of {0} on {1} off the schedule. They are told, and a late change can add predictability pay.", worker, shift];

            default:
                return null;
        }
    }

    private async Task<string> DescribeDeleteAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (period, team, _) = await ShiftScheduleToolSupport.FindPeriodAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "scheduleId"), cancellationToken);

        if (period is null)
        {
            return S["This will be refused: the schedule was not found."];
        }

        return period.PublishedVersion > 0
            ? S["This will be refused: the schedule of {0} from {1} to {2} is published.", team.Name, Day(period.StartDate), Day(period.EndDate)]
            : S["Delete the schedule of {0} from {1} to {2} with its planned shifts.", team.Name, Day(period.StartDate), Day(period.EndDate)];
    }

    private async Task<string> DescribePredictabilityPayAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var payments = arguments.Services.GetRequiredService<IPredictabilityPayService>();
        var ids = WorkforceAdminTools.ReadList(arguments, "entryIds");
        var asked = new List<string>();

        // The access rule only looks at the teams of a list the tool takes, so a longer one names nobody.
        if (ids.Count > WorkforceAdminTools.MaxBulk)
        {
            return S["This will be refused: at most {0} entries are decided at a time.", WorkforceAdminTools.MaxBulk];
        }

        foreach (var id in ids)
        {
            if (await payments.FindAsync(id, cancellationToken) is { } entry)
            {
                asked.Add(S["{0} ({1} hours)", await NameOfAsync(entry.WorkerId, cancellationToken), entry.Hours.ToString("0.##", CultureInfo.CurrentCulture)]);
            }
        }

        if (asked.Count == 0)
        {
            return S["This will be refused: no predictability pay has the ids given."];
        }

        var people = AIToolCallText.Names(asked);

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => S["Approve predictability pay for {0}. They are paid for it.", people],
            "waive" => S["Waive predictability pay for {0}. They are not paid for it.", people],
            _ => null,
        };
    }

    private async Task<string> DescribePostAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (team, _) = await OpenShiftToolSupport.FindManagedTeamAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "teamName"), cancellationToken);

        if (team is null || WorkforceAdminTools.ReadDate(arguments, "date") is not { } date)
        {
            return null;
        }

        if (PlanningInput.TryParseTime(WorkforceAdminTools.Read(arguments, "start"), out var start) && PlanningInput.TryParseTime(WorkforceAdminTools.Read(arguments, "end"), out var end))
        {
            return S["Offer an open shift to {0}: {1} from {2} to {3}. The workers who can take it are told.", team.Name, Day(date), Time(start), Time(end)];
        }

        return WorkforceAdminTools.Read(arguments, "template") is { } template
            ? S["Offer an open shift to {0}: {1}, with the times of the template '{2}'. The workers who can take it are told.", team.Name, Day(date), template]
            : null;
    }

    private async Task<string> DescribeClaimAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (shift, _) = await OpenShiftToolSupport.FindManagedShiftAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "openShiftId"), cancellationToken);

        if (shift is null)
        {
            return S["This will be refused: the open shift was not found."];
        }

        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(arguments.Services, arguments, cancellationToken);

        if (worker is null)
        {
            return null;
        }

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "assign" => S["Give the open shift on {0} to {1}. They are told.", WallSpan(shift.Start, shift.End), worker.DisplayName],
            "decline" => S["Decline the claim of {1} on the open shift on {0}. They are told.", WallSpan(shift.Start, shift.End), worker.DisplayName],
            _ => null,
        };
    }

    private async Task<string> DescribeOfferAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (worker, _) = await WorkforceAdminTools.FindWorkerAsync(arguments.Services, arguments, cancellationToken);

        if (worker is null || WorkforceAdminTools.Read(arguments, "shiftId") is not { } shiftId)
        {
            return null;
        }

        var shift = await ShiftOfAsync(arguments.Services, worker.ItemId, shiftId, cancellationToken);

        if (shift is null)
        {
            return S["This will be refused: {0} has no such shift.", worker.DisplayName];
        }

        var (target, _) = await WorkforceAdminTools.FindWorkerAsync(arguments.Services, OpenShiftToolSupport.TargetArguments(arguments), cancellationToken);

        if (!string.Equals(WorkforceAdminTools.Read(arguments, "kind"), nameof(ShiftTradeKind.Swap), StringComparison.OrdinalIgnoreCase))
        {
            return target is null
                ? S["Offer the shift of {0} on {1} to anyone on the team.", worker.DisplayName, shift]
                : S["Offer the shift of {0} on {1} to {2}.", worker.DisplayName, shift, target.DisplayName];
        }

        return target is null || await ShiftOfAsync(arguments.Services, target.ItemId, WorkforceAdminTools.Read(arguments, "targetShiftId"), cancellationToken) is not { } targetShift
            ? null
            : S["Offer to swap the shift of {0} on {1} for the shift of {2} on {3}.", worker.DisplayName, shift, target.DisplayName, targetShift];
    }

    private async Task<string> DescribeTradeAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (trade, _) = await OpenShiftToolSupport.FindManagedTradeAsync(arguments.Services, WorkforceAdminTools.Read(arguments, "tradeId"), cancellationToken);

        if (trade is null)
        {
            return S["This will be refused: the shift trade was not found."];
        }

        var (team, _) = await ShiftScheduleToolSupport.FindTeamAsync(arguments.Services, trade.TeamId, cancellationToken);
        var zone = await ShiftScheduleToolSupport.TimeZoneAsync(arguments.Services, team);
        var from = await NameOfAsync(trade.OfferedByWorkerId, cancellationToken);
        var shift = Span(trade.ShiftStartUtc, trade.ShiftEndUtc, zone);
        var taker = trade.AcceptedByWorkerId ?? trade.TargetWorkerId;

        if (taker is null && string.Equals(WorkforceAdminTools.Read(arguments, "decision"), "Accept", StringComparison.OrdinalIgnoreCase))
        {
            taker = (await WorkforceAdminTools.FindWorkerAsync(arguments.Services, arguments, cancellationToken)).Worker?.ItemId;
        }

        var to = taker is null ? S["anyone on the team"].Value : await NameOfAsync(taker, cancellationToken);

        return WorkforceAdminTools.Read(arguments, "decision")?.ToLowerInvariant() switch
        {
            "approve" => trade.TargetShiftStartUtc is { } start && trade.TargetShiftEndUtc is { } end
                ? S["Approve the swap: {2} works the shift of {0} on {1}, and {0} works theirs on {3}.", from, shift, to, Span(start, end, zone)]
                : S["Approve the trade: {2} works the shift of {0} on {1}.", from, shift, to],
            "decline" => S["Decline the trade of the shift of {0} on {1} to {2}. The shift stays as it is.", from, shift, to],
            "cancel" => S["Cancel the trade of the shift of {0} on {1}. The shift stays as it is.", from, shift],
            "accept" => S["Accept the shift of {0} on {1} in the name of {2}.", from, shift, to],
            "reject" => S["Turn down the shift of {0} on {1} in the name of {2}.", from, shift, to],
            _ => null,
        };
    }

    // The worker's shift as the tool finds it: one of the next weeks.
    private static async Task<string> ShiftOfAsync(IServiceProvider services, string workerId, string shiftId, CancellationToken cancellationToken)
    {
        var now = services.GetRequiredService<IClock>().UtcNow;
        var shifts = await services.GetRequiredService<IShiftService>().ListWorkerShiftsAsync(workerId, now, now.AddDays(OpenShiftToolSupport.TradeDays), cancellationToken);

        return shifts.FirstOrDefault(shift => shift.ItemId == shiftId) is { } found ? Span(found.StartUtc, found.EndUtc, found.TimeZoneId) : null;
    }

    private async Task<string> NameOfAsync(string workerId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(workerId) ? S["nobody"] : (await _workers.FindByIdAsync(workerId, cancellationToken))?.DisplayName ?? workerId;

    private static string Span(DateTime startUtc, DateTime endUtc, string timeZoneId)
        => WallSpan(CalendarTime.ToLocal(startUtc, timeZoneId), CalendarTime.ToLocal(endUtc, timeZoneId));

    private static string WallSpan(DateTime start, DateTime end)
        => start.ToString("g", CultureInfo.CurrentCulture) + "–" + end.ToString("t", CultureInfo.CurrentCulture);

    private static string Time(TimeOnly time)
        => time.ToString("t", CultureInfo.CurrentCulture);

    private static string Day(DateOnly day)
        => day.ToString("d", CultureInfo.CurrentCulture);
}
