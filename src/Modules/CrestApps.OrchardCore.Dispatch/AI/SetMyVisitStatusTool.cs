using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// Moves one of the signed-in technician's own visits along, as a tap on the Field page does, through
/// <see cref="IFieldSyncService.ApplyAsync"/>: Completed also completes the work order once its answers, signature and
/// photos are in, and is refused with what is missing otherwise.
/// </summary>
internal sealed class SetMyVisitStatusTool : MyVisitToolBase
{
    public const string ToolName = "setMyVisitStatus";

    private static readonly VisitStatus[] _statuses = [VisitStatus.EnRoute, VisitStatus.OnSite, VisitStatus.Paused, VisitStatus.Completed, VisitStatus.Incomplete];

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "visit": { "type": "string", "description": "One of your visits, by its number (V-000012) or its work order's (WO-000012), from listMyVisits." },
        "status": { "type": "string", "enum": ["EnRoute", "OnSite", "Paused", "Completed", "Incomplete"], "description": "Where the visit is now." },
        "note": { "type": "string", "description": "A note for the visit's history, such as why it is paused or incomplete." }
      },
      "required": ["visit", "status"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Moves one of the signed-in technician's own visits to En route, On site, Paused, Completed or Incomplete, with a note. En route can text or email the customer when customer notices are on. Completed also completes the work order once its answers, signature and photos are in; otherwise it says what is missing.";

    public override JsonElement JsonSchema => _schema;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, StaffMember worker, CancellationToken cancellationToken)
    {
        if (!DispatchAdminTools.TryReadEnum<VisitStatus>(arguments, "status", out var status) || !_statuses.Contains(status))
        {
            return "The status must be EnRoute, OnSite, Paused, Completed or Incomplete.";
        }

        var (visit, refused) = await FindMyVisitAsync(services, worker, DispatchAdminTools.Read(arguments, "visit"), cancellationToken);

        if (visit is null)
        {
            return refused;
        }

        var previous = visit.Status;
        var command = Command(services, FieldCommandKind.Status, visit);

        command.Status = status;
        command.Text = DispatchAdminTools.Read(arguments, "note");

        var result = (await services.GetRequiredService<IFieldSyncService>().ApplyAsync(worker.ItemId, [command], user.Identity?.Name ?? worker.DisplayName, cancellationToken)).Single();

        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        if (result.Outcome == FieldCommandOutcome.Rejected)
        {
            return $"{visit.Number} was not moved: {result.Reason}";
        }

        var changed = await services.GetRequiredService<IDispatchService>().FindAsync(visit.ItemId, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            visit = visit.Number,
            previousStatus = previous.ToString(),
            status = (changed ?? visit).Status.ToString(),
        }, JsonOptions);
    }
}
