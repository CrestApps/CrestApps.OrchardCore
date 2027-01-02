using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Returns one CRM activity by its ID, with the fields <see cref="ActivityToolSupport.DescribeFullAsync"/> returns.
/// </summary>
public sealed class GetOmnichannelActivityTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getOmnichannelActivity";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The ID of the activity, from listOmnichannelActivities."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns one activity: contact, subject type, channel, schedule, assignment, status, attempts, disposition, instructions, notes, hand-off summary and whether an AI session ran it. For an open one it also lists the dispositions it can be completed with and what each one does. Times are in the user's time zone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var id = AIModuleTools.ReadString(arguments, "id");

        if (id is null)
        {
            return "Give the ID of the activity in id. Call listOmnichannelActivities to find it.";
        }

        var activity = await services.GetRequiredService<IOmnichannelActivityManager>().FindByIdAsync(id, cancellationToken);

        if (activity is null)
        {
            return $"No activity has the ID '{id}'. Call listOmnichannelActivities to find it.";
        }

        return AIModuleTools.Json(await ActivityToolSupport.DescribeFullAsync(services, activity));
    }
}
