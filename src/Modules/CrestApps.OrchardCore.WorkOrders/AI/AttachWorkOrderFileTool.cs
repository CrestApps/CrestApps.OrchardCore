using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.WorkOrders.AI;

/// <summary>
/// Adds a photo or document already in the media library to a work order, through
/// <see cref="WorkOrderService.AttachAsync"/>, as the technician app and the field service API do. The file must exist.
/// </summary>
internal sealed class AttachWorkOrderFileTool : WorkOrderToolBase
{
    public const string ToolName = "attachWorkOrderFile";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "number": { "type": "string", "description": "The work order's number, such as WO-000123, from listWorkOrders. Its ID works too." },
        "path": { "type": "string", "description": "The file's path in the media library, such as work-orders/WO-000123/boiler.jpg." }
      },
      "required": ["number", "path"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Adds a photo or document that is already in the media library to a work order, such as a photo of the job a type needs before it can be completed. A file already on the work order is not added twice.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => WorkOrdersPermissions.ManageWorkOrders;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var workOrder = await WorkOrderToolSupport.FindWorkOrderAsync(services, WorkOrderToolSupport.Read(arguments, "number"), cancellationToken);

        if (workOrder is null)
        {
            return WorkOrderToolSupport.WorkOrderNotFound;
        }

        var path = WorkOrderToolSupport.Read(arguments, "path")?.TrimStart('/');

        if (path is null)
        {
            return "Give the file's path in the media library.";
        }

        var media = services.GetService<IMediaFileStore>();

        if (media is null)
        {
            return "Nothing was attached: the media library is off on this site.";
        }

        if (await media.GetFileInfoAsync(path) is not { IsDirectory: false })
        {
            return $"Nothing was attached: the media library has no file at '{path}'.";
        }

        var result = await services.GetRequiredService<WorkOrderService>().AttachAsync(workOrder.ItemId, path, user.Identity?.Name, cancellationToken);

        if (!result.Succeeded)
        {
            WorkOrderToolSupport.Forget(services, workOrder);

            return "Nothing was attached: " + string.Join(" ", result.Errors);
        }

        if (await WorkOrderToolSupport.SaveAsync(services, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return WorkOrderToolSupport.Json(new
        {
            attached = true,
            id = result.WorkOrder.ItemId,
            number = result.WorkOrder.Number,
            path,
            attachments = result.WorkOrder.Attachments,
            adminPath = WorkOrderToolSupport.WorkOrderPath(services, result.WorkOrder.ItemId),
        });
    }
}
