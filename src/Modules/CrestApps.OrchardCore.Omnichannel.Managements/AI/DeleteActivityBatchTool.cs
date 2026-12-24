using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Deletes an activity load record, as the Delete action of the Load Activities page does, never while it is loading. A
/// loaded batch may be removed too: the activities it loaded are kept.
/// </summary>
public sealed class DeleteActivityBatchTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteActivityBatch";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The ID of the load to delete, from listActivityBatches."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an activity load record. Refused while it is loading. The activities it already created are kept.";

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
            return "Nothing was deleted: give the ID of the load in id.";
        }

        var manager = services.GetRequiredService<ICatalogManager<OmnichannelActivityBatch>>();
        var batch = await manager.FindByIdAsync(id, cancellationToken);

        if (batch is null)
        {
            return $"Nothing was deleted: no activity load has the ID '{id}'. Call listActivityBatches to find it.";
        }

        // A load is never removed while it is being loaded: the load reads it again as it commits, and would store it a
        // second time.
        if (batch.Status is OmnichannelActivityBatchStatus.Started or OmnichannelActivityBatchStatus.Loading)
        {
            return $"Nothing was deleted: the load '{batch.DisplayText}' is being loaded and can't be removed.";
        }

        if (!await manager.DeleteAsync(batch, cancellationToken))
        {
            return $"Unable to remove the activity load '{batch.DisplayText}'.";
        }

        return AIModuleTools.Json(new
        {
            deleted = new
            {
                id = batch.ItemId,
                displayText = batch.DisplayText,
                status = batch.Status.ToString(),
            },
            note = batch.Status == OmnichannelActivityBatchStatus.Loaded
                ? "The activities it loaded were kept."
                : null,
        });
    }
}
