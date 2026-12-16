using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using YesSql;
using YesSql.Services;
using YSession = YesSql.ISession;

// "Name" and "Description" here are recipe step JSON property names, not this tool's own Name and Description.
#pragma warning disable CA1507

namespace CrestApps.OrchardCore.AI.Agent.Widgets;

/// <summary>
/// What the layer tools share. The layers are read and saved through Orchard Core's <c>Layers</c> deployment and
/// recipe steps (the layer service lives in the Layers module, which this module doesn't reference); the widgets are
/// content items of the Widget stereotype with a <c>LayerMetadata</c> part, changed through the content manager so the
/// Layers module's handlers refresh what the site shows (issue 1412, O7). Deleting a layer waits for Orchard Core (D5).
/// </summary>
internal static class LayerSupport
{
    public const string MetadataPart = "LayerMetadata";

    private const int MaxWidgets = 200;

    public static async Task<JsonArray> ReadLayersAsync(IServiceProvider services)
    {
        var steps = await DeploymentPlanRunner.RunStepAsync(services, "AllLayersDeploymentStep");
        var step = steps?.FirstOrDefault(candidate => string.Equals(candidate["name"]?.GetValue<string>(), "Layers", StringComparison.OrdinalIgnoreCase));

        return step is null ? null : step["Layers"] as JsonArray ?? [];
    }

    public static async Task<List<ContentTypeDefinition>> GetWidgetTypesAsync(IServiceProvider services)
        => (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync())
            .Where(type => type.StereotypeEquals("Widget"))
            .ToList();

    public static async Task<(List<ContentItem> Widgets, bool Truncated)> ListWidgetsAsync(IServiceProvider services)
    {
        var types = (await GetWidgetTypesAsync(services)).Select(type => type.Name).ToArray();

        if (types.Length == 0)
        {
            return ([], false);
        }

        // One more than is listed tells whether some were left out.
        var items = (await services.GetRequiredService<YSession>()
            .Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType.IsIn(types))
            .Take(MaxWidgets + 1)
            .ListAsync()).ToList();

        return (items.Take(MaxWidgets).Where(item => GetMetadata(item) is not null).ToList(), items.Count > MaxWidgets);
    }

    public static JsonObject GetMetadata(ContentItem item)
        => JObject.FromObject(item)?[MetadataPart] as JsonObject;

    public static object Describe(ContentItem item)
    {
        var metadata = GetMetadata(item);

        return new
        {
            contentItemId = item.ContentItemId,
            contentType = item.ContentType,
            title = item.DisplayText,
            layer = SiteDesignSteps.Text(metadata, "Layer"),
            zone = SiteDesignSteps.Text(metadata, "Zone"),
            position = metadata?["Position"]?.GetValue<double>(),
            renderTitle = metadata?["RenderTitle"]?.GetValue<bool>(),
            published = item.Published,
        };
    }

    public static string Find(JsonArray layers, string name)
        => layers.OfType<JsonObject>()
            .Select(layer => SiteDesignSteps.Text(layer, "Name"))
            .FirstOrDefault(layerName => string.Equals(layerName, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Lists the layers with their rules and the widgets on each, by zone and position.
/// </summary>
public sealed class ListLayersTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listLayers";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the layers with their rules (conditions) and the widgets on each layer, by zone and position, with the widget types that can be added.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageLayers))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var layers = await LayerSupport.ReadLayersAsync(services);

        if (layers is null)
        {
            return SiteDesignSteps.FeatureOff("Layers");
        }

        var (widgets, truncated) = await LayerSupport.ListWidgetsAsync(services);

        return AgentToolResults.Json(new
        {
            layers = layers.OfType<JsonObject>().Select(layer => new
            {
                name = SiteDesignSteps.Text(layer, "Name"),
                description = SiteDesignSteps.Text(layer, "Description"),
                rule = layer["LayerRule"]?.DeepClone(),
            }).ToList(),
            widgets = widgets.Select(LayerSupport.Describe).ToList(),
            truncated = truncated ? true : (bool?)null,
            widgetTypes = (await LayerSupport.GetWidgetTypesAsync(services)).Select(type => type.Name).ToArray(),
            note = "A widget shows in its zone, ordered by position, on the pages where its layer's rule is true." +
                (truncated ? " The site has more widgets than are listed here; the rest are on the admin's Widgets page." : string.Empty),
        });
    }
}

/// <summary>
/// Creates or changes a layer and its rule through Orchard Core's <c>Layers</c> recipe step, which refuses conditions
/// whose feature is off. Its widgets stay on it.
/// </summary>
public sealed class SaveLayerTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveLayer";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The layer's name. A name no layer has creates one." },
        "description": { "type": "string" },
        "conditions": { "type": "array", "items": { "type": "object" }, "description": "The conditions of the layer's rule, in the shape listLayers returns them under rule.Conditions (each has Name, the condition type, and its values). Replaces the conditions; leave it out to keep them." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a layer and its rule (the conditions that decide on which pages its widgets show). Conditions given replace the rule's conditions.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageLayers))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was saved: give the layer's name.";
        }

        if (!AgentToolArguments.TryReadJsonArray(arguments, "conditions", out var conditions))
        {
            return "Nothing was saved: conditions must be a list.";
        }

        var layers = await LayerSupport.ReadLayersAsync(services);

        if (layers is null)
        {
            return SiteDesignSteps.FeatureOff("Layers");
        }

        var existing = layers.OfType<JsonObject>().FirstOrDefault(layer => string.Equals(SiteDesignSteps.Text(layer, "Name"), name.Trim(), StringComparison.OrdinalIgnoreCase));

        if (conditions?.OfType<JsonObject>().Any(condition => string.IsNullOrWhiteSpace(SiteDesignSteps.Text(condition, "Name"))) == true)
        {
            return "Nothing was saved: every condition needs its Name, the condition type, as listLayers shows them.";
        }

        arguments.TryGetFirstString("description", out var description);

        var layerStep = new JsonObject
        {
            ["Name"] = SiteDesignSteps.Text(existing, "Name") ?? name.Trim(),
            ["Description"] = description ?? SiteDesignSteps.Text(existing, "Description"),
        };

        if (conditions is not null)
        {
            layerStep["LayerRule"] = new JsonObject
            {
                ["ConditionId"] = existing?["LayerRule"]?["ConditionId"]?.DeepClone(),
                ["Conditions"] = conditions.DeepClone(),
            };
        }
        else if (existing?["LayerRule"] is JsonObject rule)
        {
            layerStep["LayerRule"] = rule.DeepClone();
        }

        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, "Layers", new JsonObject
            {
                ["name"] = "Layers",
                ["Layers"] = new JsonArray(layerStep),
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the conditions could not be read ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new { saved = true, created = existing is null, name = layerStep["Name"]?.GetValue<string>() });
    }
}

/// <summary>
/// Adds a widget to a layer, or changes one, through the content manager: the widget is a content item of a Widget
/// type whose <c>LayerMetadata</c> part names its layer, zone and position. It needs the permission to manage layers
/// and the content permissions on the widget, and is published unless <c>isDraft</c> is set.
/// </summary>
public sealed class SaveLayerWidgetTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveLayerWidget";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": { "type": "string", "description": "The widget to change, from listLayers. Leave it out to add one." },
        "contentType": { "type": "string", "description": "For a new widget: its Widget type, from listLayers' widgetTypes." },
        "layer": { "type": "string", "description": "The layer it shows on." },
        "zone": { "type": "string", "description": "The zone of the theme, such as Content or Footer." },
        "position": { "type": "number", "description": "Its order in the zone; lower comes first." },
        "renderTitle": { "type": "boolean", "description": "Whether the widget's title shows." },
        "title": { "type": "string", "description": "The widget's title." },
        "parts": { "type": "object", "description": "The widget's other parts and fields, keyed by part name, in the shape getContentItemSchema gives for the type." },
        "isDraft": { "type": "boolean", "description": "Saves a draft instead of publishing." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a widget to a layer, in a zone at a position, or changes one: its layer, zone, position, title and parts. It is published unless isDraft is set.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AgentToolAuthorization.GetCaller(services);

        if (caller is null || !await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageLayers))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "parts", out var parts))
        {
            return "Nothing was saved: parts must be an object keyed by part name.";
        }

        var layers = await LayerSupport.ReadLayersAsync(services);

        if (layers is null)
        {
            return SiteDesignSteps.FeatureOff("Layers");
        }

        arguments.TryGetFirstString("contentItemId", out var contentItemId);
        arguments.TryGetFirstString("contentType", out var contentType);
        arguments.TryGetFirstString("layer", out var layerName);
        arguments.TryGetFirstString("zone", out var zone);
        arguments.TryGetFirstString("title", out var title);
        var isDraft = arguments.TryGetFirst<bool>("isDraft", out var draft) && draft;

        var contentManager = services.GetRequiredService<IContentManager>();
        var isNew = string.IsNullOrWhiteSpace(contentItemId);
        ContentItem item;
        ContentTypeDefinition definition;

        if (isNew)
        {
            definition = (await LayerSupport.GetWidgetTypesAsync(services)).FirstOrDefault(type => string.Equals(type.Name, contentType?.Trim(), StringComparison.OrdinalIgnoreCase));

            if (definition is null)
            {
                return $"Nothing was saved: '{contentType}' is not a Widget type. listLayers lists the widget types.";
            }

            if (string.IsNullOrWhiteSpace(layerName) || string.IsNullOrWhiteSpace(zone))
            {
                return "Nothing was saved: a new widget needs its layer and zone.";
            }

            item = await contentManager.NewAsync(definition.Name);
            item.Owner = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        }
        else
        {
            var latest = await contentManager.GetAsync(contentItemId.Trim(), VersionOptions.Latest);

            if (latest is null || LayerSupport.GetMetadata(latest) is null)
            {
                return $"Nothing was saved: there is no widget '{contentItemId.Trim()}' on a layer. Use listLayers to find it.";
            }

            if (!await IsAllowedAsync(services, latest, isDraft))
            {
                return AIToolCallerAuthorization.NotAllowedMessage;
            }

            // The change is made and checked on a copy: a refused one must not leave a draft behind.
            item = NestedContentItemTree.ToContentItem(services, NestedContentItemTree.ToJson(services, latest));
            definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(item.ContentType);
        }

        if (isNew && !await IsAllowedAsync(services, item, isDraft))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var problem = ContentPartsGuard.FindProblem(definition, parts, item);

        if (problem is not null)
        {
            return $"Nothing was saved: {problem}";
        }

        var metadata = LayerSupport.GetMetadata(item) ?? [];

        if (!string.IsNullOrWhiteSpace(layerName))
        {
            var layer = LayerSupport.Find(layers, layerName);

            if (layer is null)
            {
                return $"Nothing was saved: there is no layer '{layerName}'. listLayers lists them; saveLayer creates one.";
            }

            metadata["Layer"] = layer;
        }

        if (!string.IsNullOrWhiteSpace(zone))
        {
            metadata["Zone"] = zone.Trim();
        }

        if (arguments.TryGetFirst<double>("position", out var position))
        {
            metadata["Position"] = position;
        }

        if (arguments.TryGetFirst<bool>("renderTitle", out var renderTitle))
        {
            metadata["RenderTitle"] = renderTitle;
        }

        var payload = new JsonObject
        {
            [nameof(ContentItem.ContentType)] = item.ContentType,
            [LayerSupport.MetadataPart] = metadata.DeepClone(),
        };

        foreach (var part in parts ?? [])
        {
            payload[part.Key] = part.Value?.DeepClone();
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            payload[nameof(ContentItem.DisplayText)] = title.Trim();
        }

        var preparation = services.GetService<ContentItemPreparationService>();

        if (preparation is null)
        {
            return "Nothing was saved: the content tools are off on this site (they need the Contents feature).";
        }

        item = await preparation.PrepareAsync(definition, payload, item, cancellationToken);

        // The new parts can need more than the old ones did, such as Manage Liquid templates for a nested widget.
        if (!await IsAllowedAsync(services, item, isDraft))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var validation = await contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            return $"Nothing was saved: {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}".TrimEnd();
        }

        if (isNew)
        {
            await contentManager.CreateAsync(item, VersionOptions.Draft);
        }
        else
        {
            item = await contentManager.GetAsync(item.ContentItemId, VersionOptions.DraftRequired);
            item = await preparation.PrepareAsync(definition, payload, item, cancellationToken);
            await contentManager.UpdateAsync(item);
        }

        if (isDraft)
        {
            await contentManager.SaveDraftAsync(item);
        }
        else
        {
            await contentManager.PublishAsync(item);
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = isNew,
            widget = LayerSupport.Describe(item),
        });
    }

    private static async Task<bool> IsAllowedAsync(IServiceProvider services, ContentItem item, bool isDraft)
        => await AgentToolAuthorization.IsAuthorizedAsync(services, CommonPermissions.EditContent, item) &&
            (isDraft || await AgentToolAuthorization.IsAuthorizedAsync(services, CommonPermissions.PublishContent, item));
}

/// <summary>
/// Moves a widget to another zone or position, as the drag and drop of the Layers admin page does: the widget's
/// <c>LayerMetadata</c> changes through the content manager, and a published widget is published again.
/// </summary>
public sealed class MoveLayerWidgetTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "moveLayerWidget";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": { "type": "string", "description": "The widget, from listLayers." },
        "zone": { "type": "string", "description": "The zone to move it to. Leave it out to keep its zone." },
        "position": { "type": "number", "description": "Its new order in the zone; lower comes first." }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Moves a widget to another zone or position on its layer.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageLayers))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("contentItemId", out var contentItemId);
        arguments.TryGetFirstString("zone", out var zone);
        var hasPosition = arguments.TryGetFirst<double>("position", out var position);

        if (string.IsNullOrWhiteSpace(zone) && !hasPosition)
        {
            return "Nothing was moved: give the zone, the position, or both.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var latest = string.IsNullOrWhiteSpace(contentItemId) ? null : await contentManager.GetAsync(contentItemId.Trim(), VersionOptions.Latest);

        if (latest is null || LayerSupport.GetMetadata(latest) is null)
        {
            return $"Nothing was moved: there is no widget '{contentItemId}' on a layer. Use listLayers to find it.";
        }

        var wasPublished = latest.Published;
        var item = await contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);
        var metadata = LayerSupport.GetMetadata(item);

        if (!string.IsNullOrWhiteSpace(zone))
        {
            metadata["Zone"] = zone.Trim();
        }

        if (hasPosition)
        {
            metadata["Position"] = position;
        }

        item.Merge(new JsonObject { [LayerSupport.MetadataPart] = metadata.DeepClone() });
        await contentManager.UpdateAsync(item);

        if (wasPublished)
        {
            await contentManager.PublishAsync(item);
        }
        else
        {
            await contentManager.SaveDraftAsync(item);
        }

        return AgentToolResults.Json(new { moved = true, widget = LayerSupport.Describe(item) });
    }
}
