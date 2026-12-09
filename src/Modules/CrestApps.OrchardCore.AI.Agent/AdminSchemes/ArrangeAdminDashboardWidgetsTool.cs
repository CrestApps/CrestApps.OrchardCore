using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.AdminSchemes;

/// <summary>
/// Lists the admin dashboard's widgets, or moves and resizes them, as the dashboard's Manage mode does: each widget is a
/// content item of the DashboardWidget stereotype whose <c>DashboardPart</c> holds its position, width and height; the
/// change goes through the content manager and a published widget is published again (issue 1412, O6).
/// </summary>
public sealed class ArrangeAdminDashboardWidgetsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "arrangeAdminDashboardWidgets";

    private const string DashboardPart = "DashboardPart";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "widgets": {
          "type": "array",
          "description": "The widgets to move or resize: contentItemId, and position (order; lower first), width (1 to 6 columns) and height (1 to 6 rows) as needed. Leave it out to list the widgets.",
          "items": { "type": "object" }
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the admin dashboard's widgets with their position and size, or moves and resizes them.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageAdminDashboard))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var types = (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync())
            .Where(type => type.StereotypeEquals("DashboardWidget"))
            .Select(type => type.Name)
            .ToArray();

        if (!AgentToolArguments.TryReadJsonArray(arguments, "widgets", out var changes))
        {
            return "Nothing was changed: widgets must be a list.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();

        if (changes is null || changes.Count == 0)
        {
            var widgets = types.Length == 0
                ? []
                : await services.GetRequiredService<YSession>()
                    .Query<ContentItem, ContentItemIndex>(index => index.Latest && index.ContentType.IsIn(types))
                    .Take(100)
                    .ListAsync(cancellationToken);

            return AgentToolResults.Json(new
            {
                widgets = widgets.OrderBy(GetPosition).Select(Describe).ToList(),
                note = "Send widgets with contentItemId and the new position, width or height to arrange them.",
            });
        }

        var problems = new List<string>();
        var planned = new List<(ContentItem Latest, JsonObject Change)>();

        foreach (var change in changes.OfType<JsonObject>())
        {
            var id = change["contentItemId"]?.GetValue<string>();
            var latest = string.IsNullOrWhiteSpace(id) ? null : await contentManager.GetAsync(id.Trim(), VersionOptions.Latest);

            if (latest is null || !types.Contains(latest.ContentType, StringComparer.Ordinal))
            {
                problems.Add($"'{id}' is not a dashboard widget.");

                continue;
            }

            foreach (var (name, minimum, maximum) in new[] { ("width", 1, 6), ("height", 1, 6) })
            {
                if (change[name] is JsonValue value && (!value.TryGetValue<int>(out var number) || number < minimum || number > maximum))
                {
                    problems.Add($"the {name} of '{id}' must be from {minimum} to {maximum}.");
                }
            }

            planned.Add((latest, change));
        }

        if (problems.Count > 0)
        {
            return $"Nothing was changed: {string.Join(" ", problems)}";
        }

        var arranged = new List<object>();

        foreach (var (latest, change) in planned)
        {
            var wasPublished = latest.Published;
            var item = await contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);
            var part = (JObject.FromObject(item)?[DashboardPart] as JsonObject)?.DeepClone() as JsonObject ?? [];

            if (change["position"] is JsonValue position && position.TryGetValue<double>(out var order))
            {
                part["Position"] = order;
            }

            foreach (var (name, property) in new[] { ("width", "Width"), ("height", "Height") })
            {
                if (change[name] is JsonValue value && value.TryGetValue<int>(out var number))
                {
                    part[property] = number;
                }
            }

            item.Merge(new JsonObject { [DashboardPart] = part });
            await contentManager.UpdateAsync(item);

            if (wasPublished)
            {
                await contentManager.PublishAsync(item);
            }
            else
            {
                await contentManager.SaveDraftAsync(item);
            }

            arranged.Add(Describe(item));
        }

        return AgentToolResults.Json(new { arranged });
    }

    private static double GetPosition(ContentItem item)
        => JObject.FromObject(item)?[DashboardPart]?["Position"] is JsonValue position && position.TryGetValue<double>(out var order) ? order : 0;

    private static object Describe(ContentItem item)
    {
        var part = JObject.FromObject(item)?[DashboardPart] as JsonObject;

        return new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            contentType = item.ContentType,
            position = GetPosition(item),
            width = part?["Width"] is JsonValue width && width.TryGetValue<int>(out var columns) ? columns : 1,
            height = part?["Height"] is JsonValue height && height.TryGetValue<int>(out var rows) ? rows : 1,
        };
    }
}
