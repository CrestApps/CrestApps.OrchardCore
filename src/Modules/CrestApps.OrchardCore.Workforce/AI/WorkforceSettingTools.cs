using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Workforce.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Workforce.AI;

internal abstract class WorkforceSettingTool(string operation) : AIFunction
{
    public override JsonElement JsonSchema { get; } = BuildSchema(operation);

    private static JsonElement BuildSchema(string operation)
    {
        var properties = new JsonObject
        {
            ["kind"] = new JsonObject { ["type"] = "string" },
            ["id"] = new JsonObject { ["type"] = "string" },
        };
        var required = new JsonArray("kind");
        if (operation == "save")
        {
            properties["values"] = new JsonObject { ["type"] = "object" };
            required.Add("values");
        }
        else if (operation == "delete")
        {
            required.Add("id");
        }

        return JsonSerializer.SerializeToElement(new { type = "object", properties, required, additionalProperties = false });
    }

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var user = services.GetService<IUserAccessor>()?.User ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
        var kind = WorkforceAdminTools.Read(arguments, "kind");
        var id = WorkforceAdminTools.Read(arguments, "id");
        if (user?.Identity?.IsAuthenticated != true)
        {
            return "Sign in to manage workforce settings.";
        }

        var settings = services.GetServices<IWorkforceSetting>().ToList();
        var setting = settings.SingleOrDefault(x => x.Kind == kind);
        if (setting == null)
        {
            return "Choose an enabled kind from " + string.Join(", ", settings.Select(x => x.Kind).Order(StringComparer.Ordinal));
        }

        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)) ||
            (arguments.ContainsKey("id") || operation == "delete") && string.IsNullOrWhiteSpace(id))
        {
            return "Check the setting id and field names.";
        }

        var values = arguments.TryGetValue("values", out var raw) ? JsonSerializer.SerializeToNode(raw) as JsonObject : null;
        var result = await setting.ExecuteAsync(services, user, operation, id, values, cancellationToken);
        return result is string message ? message : JsonSerializer.Serialize(result, JsonSerializerOptions.Web);
    }
}

internal sealed class GetWorkforceSettingTool() : WorkforceSettingTool("get")
{
    public const string ToolName = "getWorkforceSetting";

    public override string Name => ToolName;

    public override string Description => "Returns the editable values and schema for a workforce setting. Omit id for the creation schema.";
}

internal sealed class SaveWorkforceSettingTool() : WorkforceSettingTool("save")
{
    public const string ToolName = "saveWorkforceSetting";

    public override string Name => ToolName;

    public override string Description => "Creates or changes a workforce setting. Use getWorkforceSetting first. Omit id to create. Supplied lists replace their previous contents.";
}

internal sealed class DeleteWorkforceSettingTool() : WorkforceSettingTool("delete")
{
    public const string ToolName = "deleteWorkforceSetting";

    public override string Name => ToolName;

    public override string Description => "Deletes a workforce setting after checking its references. Use the exact kind and id.";
}
