using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI;

internal sealed class RequestTimeOffForWorkerTool : WorkforceAdminToolBase
{
    public const string ToolName = "requestTimeOffForWorker";

    public override string Name => ToolName;

    public override string Description => "Requests time off for a worker you manage. Set checkOnly to true to preview the outcome without submitting.";

    protected override Permission Permission => WorkforcePermissions.ApproveTimeOff;

    public override JsonElement JsonSchema { get; } = BuildSchema();

    private static JsonElement BuildSchema()
    {
        var schema = JsonNode.Parse(new RequestTimeOffTool().JsonSchema.GetRawText());
        schema["properties"]["workerId"] = new JsonObject { ["type"] = "string" };
        schema["required"].AsArray().Add("workerId");
        return JsonSerializer.SerializeToElement(schema);
    }

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (WorkforceAdminTools.Read(arguments, "workerId") is not { } id ||
            await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(id, cancellationToken) is not { } worker ||
            !await services.GetRequiredService<IWorkforceScopeService>().ManagesWorkerAsync(user, worker, cancellationToken))
        {
            return "Choose a worker you manage.";
        }

        return await RequestTimeOffTool.RequestAsync(arguments, services, user, worker.ItemId, false, cancellationToken);
    }
}
