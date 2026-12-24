using System.Text.Json;
using CrestApps.OrchardCore.Seo.Drivers;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads or changes a content item's own schema.org values: the properties its content type leaves to editors, and
/// whether the item publishes structured data at all. Changes are saved to a draft; it never publishes.
/// </summary>
internal sealed class SetContentItemSchemaOrgTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setContentItemSchemaOrg";

    internal const int MaximumValueLength = 2_000;

    private const string PartName = nameof(SchemaOrgPart);

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        },
        "values": {
          "type": "object",
          "additionalProperties": { "type": "string" },
          "description": "The schema.org properties to set, by name, such as {\"author\": \"Contoso editorial team\"}. Only the properties the content type leaves to editors can be set. An empty string removes a value."
        },
        "disabled": {
          "type": "boolean",
          "description": "Whether this item publishes no structured data of its own."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes a content item's own schema.org values, the properties its content type's Schema.org part leaves to editors, in a DRAFT for an editor to review and publish. It never publishes. Call it with only contentItemId to read the schema.org type, the properties that can be set and their current values. Map properties to fields of the type with configureContentTypeSchemaOrg instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "values", "disabled"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item has the id '{contentItemId}'.";
        }

        var typeDefinition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(contentItem.ContentType);
        var typePart = typeDefinition?.Parts.FirstOrDefault(part => part.Name == PartName || part.PartDefinition.Name == PartName);

        if (typePart is null)
        {
            return $"The content type '{contentItem.ContentType}' has no Schema.org part. Set its schema.org type with configureContentTypeSchemaOrg, which adds the part.";
        }

        var settings = typePart.GetSettings<SchemaOrgPartSettings>();
        var fields = SchemaOrgPartDisplayDriver.BuildFields(settings);

        if (!TryReadValues(arguments, out var values, out var error))
        {
            return error;
        }

        var disabled = ReadBoolean(arguments, "disabled");

        if (values is null && disabled is null)
        {
            contentItem.TryGet<SchemaOrgPart>(out var part);

            return ToJson(new
            {
                contentItemId,
                schemaType = settings.SchemaType,
                disabled = part?.Disabled ?? false,
                values = part?.Values ?? [],
                editableProperties = fields.Select(field => new
                {
                    name = field.Name,
                    hint = field.Hint,
                    kind = field.Kind,
                    level = field.Level,
                    options = field.Options.Count == 0 ? null : field.Options,
                }),
                message = fields.Count == 0 ? "The content type leaves no property to editors: every value comes from its fields. Use configureContentTypeSchemaOrg to change the mapping." : null,
            });
        }

        var editable = fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);

        if (values?.Keys.FirstOrDefault(name => !editable.Contains(name)) is { } notEditable)
        {
            return editable.Count == 0
                ? $"Nothing was changed: the content type '{contentItem.ContentType}' leaves no schema.org property to editors. Map '{notEditable}' with configureContentTypeSchemaOrg, with the source Editor to set it here."
                : $"Nothing was changed: '{notEditable}' is not a property this content type leaves to editors. They are: {string.Join(", ", editable)}.";
        }

        if (values?.FirstOrDefault(pair => pair.Value?.Length > MaximumValueLength) is { Key: not null } tooLong)
        {
            return $"Nothing was changed: the value of '{tooLong.Key}' is longer than {MaximumValueLength} characters.";
        }

        contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
        contentItem.Alter<SchemaOrgPart>(part =>
        {
            var current = new Dictionary<string, string>(part.Values ?? [], StringComparer.Ordinal);

            foreach (var (name, value) in values ?? [])
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    current.Remove(name);
                }
                else
                {
                    current[name] = value.Trim();
                }
            }

            // Only the properties the content type leaves to editors are kept, as in the editor.
            part.Values = current
                .Where(pair => editable.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            part.Disabled = disabled ?? part.Disabled;
        });

        var errors = await SaveDraftAsync(services, contentItem);

        if (errors.Count > 0)
        {
            return $"The draft was not saved: {string.Join(" ", errors)}";
        }

        var saved = contentItem.GetOrCreate<SchemaOrgPart>();

        return ToJson(new
        {
            saved = "draft",
            contentItemId,
            schemaType = settings.SchemaType,
            disabled = saved.Disabled,
            values = saved.Values,
            editorUrl = await GetEditorPathAsync(services, contentItem),
            message = "Saved to a draft. The page's structured data changes after an editor reviews and publishes the draft.",
        });
    }

    private static bool TryReadValues(AIFunctionArguments arguments, out Dictionary<string, string> values, out string error)
    {
        values = null;
        error = null;

        if (!arguments.TryGetValue("values", out var raw) || raw is null)
        {
            return true;
        }

        var element = raw is JsonElement json ? json : JsonSerializer.SerializeToElement(raw);

        if (element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            error = "Nothing was changed: values must be an object such as {\"author\": \"Contoso editorial team\"}.";

            return false;
        }

        values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            values[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Null => null,
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => property.Value.GetRawText(),
                _ => null,
            };

            if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                error = $"Nothing was changed: the value of '{property.Name}' must be text.";

                return false;
            }
        }

        return true;
    }
}
