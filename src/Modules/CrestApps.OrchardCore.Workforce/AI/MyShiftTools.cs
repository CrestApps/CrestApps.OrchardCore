using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Workforce.Controllers;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class SaveMyAvailabilityTool : WorkforceAIToolBase
{
    public const string ToolName = "saveMyAvailability";

    public override string Name => ToolName;

    public override string Description => "Reads your weekly availability. Supply availability to replace all days, one per line, for example Tuesday 08:00-12:00 preferred or Saturday unavailable.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"availability": {"type": "string"}}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        if (!arguments.ContainsKey("availability"))
        {
            return JsonSerializer.Serialize(new { availability = AvailabilityFormat.Write(worker.Availability) }, JsonOptions);
        }

        var errors = new List<string>();
        var windows = AvailabilityFormat.Read(Read(arguments, "availability") ?? string.Empty, errors);
        if (errors.Count > 0)
        {
            return "Check these availability lines: " + string.Join(", ", errors);
        }

        worker.Availability = windows;
        await services.GetRequiredService<IStaffMemberManager>().UpdateAsync(worker, cancellationToken: cancellationToken);
        return "Availability saved for future schedules.";
    }
}

internal sealed class OfferMyShiftTool : WorkforceAIToolBase
{
    public const string ToolName = "offerMyShift";

    public override string Name => ToolName;

    public override string Description => "Offers one of your upcoming shifts. Omit the target for an open offer. Supply both target ids for a swap.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"shiftEventId": {"type": "string"}, "targetWorkerId": {"type": "string"}, "targetShiftEventId": {"type": "string"}, "note": {"type": "string"}}, "required": ["shiftEventId"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        var shifts = await services.GetRequiredService<IShiftService>().ListWorkerShiftsAsync(worker.ItemId, now, now.AddDays(MyWorkController.ScheduleDays), cancellationToken);
        var id = Read(arguments, "shiftEventId");
        var target = Read(arguments, "targetWorkerId");
        var swap = Read(arguments, "targetShiftEventId");
        if (id is null || !shifts.Any(item => item.ItemId == id) || swap is not null && target is null)
        {
            return "Choose one of your upcoming shifts and identify the colleague for a swap.";
        }

        var result = await services.GetRequiredService<IShiftTradeService>().OfferAsync(new ShiftTradeOffer
        {
            Kind = swap is null ? ShiftTradeKind.GiveAway : ShiftTradeKind.Swap,
            ShiftEventId = id,
            TargetWorkerId = target,
            TargetShiftEventId = swap,
            Note = Read(arguments, "note"),
        }, user.Identity.Name, cancellationToken);
        return result.Succeeded ? JsonSerializer.Serialize(new { id = result.Value.ItemId, status = result.Value.Status.ToString() }, JsonOptions) : string.Join(" ", result.Errors);
    }
}

internal sealed class RespondToShiftTradeTool : WorkforceAIToolBase
{
    public const string ToolName = "respondToShiftTrade";

    private const int MaxTrades = 100;

    public override string Name => ToolName;

    public override string Description => "Lists current trades when no id is given. With an id, accept or reject an offer or cancel your own.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"id": {"type": "string"}, "decision": {"type": "string"}}, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal) ||
            await services.GetRequiredService<MyWorkPortal>().GetWorkerAsync(user) is not { } worker)
        {
            return "Your work record is unavailable.";
        }

        var trades = services.GetRequiredService<IShiftTradeService>();
        var today = await PlanningOptions.TodayAsync(services.GetRequiredService<ILocalClock>());
        var teams = worker.MembershipsOn(today).Select(item => item.TeamId).Distinct(StringComparer.Ordinal).ToArray();
        if (!arguments.ContainsKey("id") && !arguments.ContainsKey("decision"))
        {
            if (teams.Length == 0)
            {
                return JsonSerializer.Serialize(new { trades = Array.Empty<object>() }, JsonOptions);
            }

            // Each open status is asked for on its own, so finished trades never push an open one off the page; the
            // worker's own trades are too, so the team's offers never push those off.
            var (ownOffers, own) = await trades.PageAsync(new ShiftTradeQuery { TeamIds = teams, Status = ShiftTradeStatus.Offered, WorkerId = worker.ItemId }, 0, MaxTrades, cancellationToken);
            var (offers, offered) = await trades.PageAsync(new ShiftTradeQuery { TeamIds = teams, Status = ShiftTradeStatus.Offered }, 0, MaxTrades, cancellationToken);
            var (acceptances, accepted) = await trades.PageAsync(new ShiftTradeQuery { TeamIds = teams, Status = ShiftTradeStatus.Accepted, WorkerId = worker.ItemId }, 0, MaxTrades, cancellationToken);
            var timeZones = services.GetRequiredService<IWorkerTimeZoneService>();
            var rows = new List<object>();

            foreach (var item in own.Concat(offered).DistinctBy(item => item.ItemId).Concat(accepted).Where(item => teams.Contains(item.TeamId) &&
                (item.OfferedByWorkerId == worker.ItemId || item.Status == ShiftTradeStatus.Offered &&
                    (item.TargetWorkerId is null || item.TargetWorkerId == worker.ItemId))))
            {
                var zone = await timeZones.GetTeamAsync(item.TeamId, cancellationToken);

                rows.Add(new
                {
                    id = item.ItemId,
                    mine = item.OfferedByWorkerId == worker.ItemId,
                    shiftStart = WorkforceAdminTools.InZone(item.ShiftStartUtc, zone),
                    targetShiftStart = WorkforceAdminTools.InZone(item.TargetShiftStartUtc, zone),
                    timeZone = zone,
                    status = item.Status.ToString(),
                });
            }

            return JsonSerializer.Serialize(new { trades = rows, truncated = ownOffers > own.Count || offers > offered.Count || acceptances > accepted.Count }, JsonOptions);
        }

        if (Read(arguments, "id") is not { } id || await trades.FindAsync(id, cancellationToken) is not { } trade ||
            !teams.Contains(trade.TeamId) || (trade.OfferedByWorkerId != worker.ItemId && trade.TargetWorkerId is not null && trade.TargetWorkerId != worker.ItemId))
        {
            return "Trade unavailable.";
        }

        var result = Read(arguments, "decision") switch
        {
            "accept" => await trades.AcceptAsync(id, worker.ItemId, user.Identity.Name, cancellationToken),
            "reject" => await trades.RejectAsync(id, worker.ItemId, user.Identity.Name, cancellationToken),
            "cancel" when trade.OfferedByWorkerId == worker.ItemId => await trades.CancelAsync(id, user.Identity.Name, cancellationToken),
            _ => null,
        };
        if (result is null)
        {
            return "Accept or reject an offer, or cancel your own.";
        }

        return result.Succeeded ? result.Value.Status.ToString() : string.Join(" ", result.Errors);
    }
}
