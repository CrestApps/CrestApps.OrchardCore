using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.WorkOrders.AI;

/// <summary>
/// Makes a follow-up work order for the same customer, place and assets, as the Follow-up button of a work order's page
/// does, through <see cref="WorkOrderService.FollowUpAsync"/>.
/// </summary>
internal sealed class CreateFollowUpWorkOrderTool : WorkOrderToolBase
{
    public const string ToolName = "createFollowUpWorkOrder";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "number": { "type": "string", "description": "The number of the work order to follow up, such as WO-000123, from listWorkOrders. Its ID works too." },
        "summary": { "type": "string", "description": "What the follow-up is for, such as \"Fit the part that was ordered\". Leave it out for \"Follow-up to\" the work order's number." }
      },
      "required": ["number"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Makes a follow-up work order of the same type for the same customer, contact, place and assets, with what it is for. The follow-up starts new and points back to the work order it follows.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => WorkOrdersPermissions.ManageWorkOrders;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var parent = await WorkOrderToolSupport.FindWorkOrderAsync(services, WorkOrderToolSupport.Read(arguments, "number"), cancellationToken);

        if (parent is null)
        {
            return WorkOrderToolSupport.WorkOrderNotFound;
        }

        var result = await services.GetRequiredService<WorkOrderService>().FollowUpAsync(parent.ItemId, WorkOrderToolSupport.Read(arguments, "summary"), user.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            return "No follow-up was made: " + string.Join(" ", result.Errors);
        }

        if (await WorkOrderToolSupport.SaveAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return WorkOrderToolSupport.Json(new
        {
            created = true,
            follows = new { id = parent.ItemId, number = parent.Number },
            workOrder = await WorkOrderToolResults.DetailAsync(services, result.WorkOrder, cancellationToken),
        });
    }
}
