using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Copies an activity load, as the Clone action of the Load Activities page does, or creates a new, empty load of a
/// source (Manual, Automatic, Dialer, PreviewDial, PowerDial, Callback, or another a feature adds), as the page's
/// Create action starts one. A load's settings (campaign, channel, subject, filters, assignees) are then set through
/// its editor with <c>saveRecord</c> (kind <c>activityBatch</c>), which applies the editor's source-specific rules and
/// refuses a load that is no longer new.
/// </summary>
public sealed class SaveActivityBatchTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveActivityBatch";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "cloneFromId": {
          "type": "string",
          "description": "The ID of the load to copy, from listActivityBatches."
        },
        "source": {
          "type": "string",
          "description": "To create a new, empty load instead: its source, such as Manual, Automatic, Dialer, PreviewDial, PowerDial or Callback. Set its settings afterwards with saveRecord (kind activityBatch)."
        },
        "displayText": {
          "type": "string",
          "description": "The title. For a copy it defaults to the source's title followed by (copy); a new load needs one."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Copies an existing activity load as a new, unloaded load (same source, campaign, channel, subject, filters and assignees), or creates a new, empty load of a source. Saving does not load it. Set or change an unloaded load's settings with saveRecord (kind activityBatch).";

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

        if (!await AIModuleTools.IsAuthorizedAsync(services, OmnichannelConstants.Permissions.ManageActivityBatches))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var sourceId = AIModuleTools.ReadString(arguments, "cloneFromId");
        var manager = services.GetRequiredService<ICatalogManager<OmnichannelActivityBatch>>();

        if (sourceId is null)
        {
            return await CreateAsync(services, arguments, manager, cancellationToken);
        }
        var source = await manager.FindByIdAsync(sourceId, cancellationToken);

        if (source is null)
        {
            return $"Nothing was saved: no activity load has the ID '{sourceId}'. Call listActivityBatches to find it.";
        }

        var displayText = AIModuleTools.ReadString(arguments, "displayText") ?? $"{source.DisplayText} (copy)";
        var copy = ActivityBatchCloner.CreateCopy(source, await manager.NewAsync(cancellationToken: cancellationToken), displayText);

        await manager.CreateAsync(copy, cancellationToken);

        return AIModuleTools.Json(new
        {
            saved = "created",
            copiedFrom = new
            {
                id = source.ItemId,
                displayText = source.DisplayText,
            },
            load = await ListActivityBatchesTool.DescribeAsync(services, copy, full: false),
            note = "The copy has not been loaded. Review it on its edit page, then load it with loadActivityBatch.",
        });
    }

    private static async Task<object> CreateAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        ICatalogManager<OmnichannelActivityBatch> manager,
        CancellationToken cancellationToken)
    {
        var sourceName = AIModuleTools.ReadString(arguments, "source");
        var sources = services.GetRequiredService<IOptions<ActivityBatchSourceOptions>>().Value.Sources;

        if (sourceName is null || !sources.TryGetValue(sourceName, out var sourceEntry))
        {
            return $"Nothing was saved: give cloneFromId to copy a load, or source to create one: {string.Join(", ", sources.Keys)}.";
        }

        var displayText = AIModuleTools.ReadString(arguments, "displayText");

        if (displayText is null)
        {
            return "Nothing was saved: a new load needs its title in displayText.";
        }

        var batch = await manager.NewAsync(cancellationToken: cancellationToken);
        batch.Source = sourceEntry.Source;
        batch.DisplayText = displayText;

        var validation = await manager.ValidateAsync(batch, cancellationToken);

        if (validation is not null && !validation.Succeeded)
        {
            return $"Nothing was saved: {OmnichannelToolSupport.Reasons(validation)}";
        }

        await manager.CreateAsync(batch, cancellationToken);

        return AIModuleTools.Json(new
        {
            saved = "created",
            load = await ListActivityBatchesTool.DescribeAsync(services, batch, full: false),
            note = "The new load is empty and has not been loaded. Read it with getRecord (kind activityBatch) and set its campaign, channel, subject, filters and assignees with saveRecord, then preview it and load it with loadActivityBatch.",
        });
    }
}
