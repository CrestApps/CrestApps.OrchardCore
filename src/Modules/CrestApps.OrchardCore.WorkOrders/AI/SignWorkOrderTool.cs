using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.WorkOrders.AI;

/// <summary>
/// Records who signed off a work order by their typed name, as the Sign form of a work order's page does, so a type that
/// needs a signature can be completed. A drawn signature is taken on the technician's Field page, not here.
/// </summary>
internal sealed class SignWorkOrderTool : WorkOrderToolBase
{
    public const string ToolName = "signWorkOrder";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "number": { "type": "string", "description": "The work order's number, such as WO-000123, from listWorkOrders. Its ID works too." },
        "name": { "type": "string", "description": "The full name of the person who signed off the work, as they gave it." }
      },
      "required": ["number", "name"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Records who signed off a work order, by the name they gave, as the Sign form of the work order's page does. Use it only when the job says that person signed off the work; a type that needs a signature can then be completed.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => WorkOrdersPermissions.ManageWorkOrders;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var workOrder = await WorkOrderToolSupport.FindWorkOrderAsync(services, WorkOrderToolSupport.Read(arguments, "number"), cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderToolSupport.WorkOrderNotFound;
        }

        var result = await services.GetRequiredService<WorkOrderService>().SignAsync(workOrder.ItemId, WorkOrderToolSupport.Read(arguments, "name"), null, user.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            WorkOrderToolSupport.Forget(services, workOrder);

            return "The signature was not recorded: " + string.Join(" ", result.Errors);
        }

        if (await WorkOrderToolSupport.SaveAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        var signatures = new List<object>();

        foreach (var signature in result.WorkOrder.Signatures)
        {
            signatures.Add(new { name = signature.Name, at = await WorkOrderToolSupport.LocalAsync(services, signature.Utc), drawn = !string.IsNullOrEmpty(signature.ImagePath) });
        }

        return WorkOrderToolSupport.Json(new
        {
            signed = true,
            id = result.WorkOrder.ItemId,
            number = result.WorkOrder.Number,
            status = result.WorkOrder.Status.ToString(),
            signatures,
            adminPath = WorkOrderToolSupport.WorkOrderPath(services, result.WorkOrder.ItemId),
        });
    }
}
