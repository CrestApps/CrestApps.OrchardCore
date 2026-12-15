using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class ListScheduleChangesTool : WorkforceAdminToolBase
{
    public const string ToolName = "listScheduleChanges";

    public override string Name => ToolName;

    public override string Description => "Lists published schedule changes, newest first, with the actor, reason and shift times.";

    protected override Permission Permission => WorkforcePermissions.ManageSchedules;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"scheduleId":{"type":"string"},"page":{"type":"integer"},"pageSize":{"type":"integer"}},"required":["scheduleId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (period, team, error) = await ShiftScheduleToolSupport.FindPeriodAsync(services, user, WorkforceAdminTools.Read(arguments, "scheduleId"), cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var changes = await services.GetRequiredService<ISchedulePlanningService>().ListChangesAsync(period.ItemId, cancellationToken);
        var (page, size) = WorkforceAdminTools.ReadPaging(arguments);
        var zone = await ShiftScheduleToolSupport.TimeZoneAsync(services, team);
        var localClock = services.GetRequiredService<ILocalClock>();
        var rows = new List<object>();

        foreach (var change in changes.Reverse().Skip((page - 1) * size).Take(size))
        {
            rows.Add(new
            {
                kind = change.Kind.ToString(),
                change.WorkerId,
                change.PreviousWorkerId,
                beforeStart = WorkforceAdminTools.InZone(change.BeforeStartUtc, zone),
                beforeEnd = WorkforceAdminTools.InZone(change.BeforeEndUtc, zone),
                afterStart = WorkforceAdminTools.InZone(change.AfterStartUtc, zone),
                afterEnd = WorkforceAdminTools.InZone(change.AfterEndUtc, zone),
                change.Reason,
                change.ChangedBy,
                changedAt = await WorkforceAdminTools.LocalAsync(localClock, change.ChangedUtc),
            });
        }

        return WorkforceAdminTools.Json(new
        {
            page,
            total = changes.Count,
            timeZone = zone,
            changes = rows,
        });
    }
}
