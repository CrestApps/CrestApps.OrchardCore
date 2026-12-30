using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Fields;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// The Date Time fields of a content item, which Orchard Core stores in UTC. A model writes "6pm" as 18:00 whatever a schema
/// says, so the tools take and show these fields in the site's time zone, as the content editor does. Both ways: an item that
/// is read, changed and saved keeps its times.
/// </summary>
internal static class ContentItemDates
{
    private const string FieldTypeName = "DateTimeField";

    private const string ValueName = "Value";

    /// <summary>
    /// What the schema of a content item says about the field when a tool gives it to a model.
    /// </summary>
    private const string LocalDescription = "A date and time in the site's time zone, as the user said it: yyyy-MM-ddTHH:mm, such as 2027-01-15T18:00 for January 15 at 6 PM. Never convert it to UTC.";

    /// <summary>
    /// Says in a schema how the tools take the field. A recipe takes it in UTC.
    /// </summary>
    /// <param name="schema">The JSON of the schema.</param>
    /// <returns>The JSON.</returns>
    public static string DescribeAsLocal(string schema)
        => schema?.Replace(DateTimeFieldSchema.ValueDescription, LocalDescription, StringComparison.Ordinal);

    /// <summary>
    /// Changes the local times a model gave to the UTC times Orchard Core stores. Call it once for each payload, before the
    /// payload is used.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="payload">The JSON of the content item, with the items nested in it.</param>
    /// <param name="contentType">The content type of the content item.</param>
    /// <returns>Why a time can't be read, or <see langword="null"/>.</returns>
    public static async Task<string> ToUtcAsync(IServiceProvider services, JsonObject payload, string contentType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(payload);

        var changes = new List<(JsonObject Field, string Name, string Value)>();

        await foreach (var (field, name, value, label) in FindAsync(services, payload, contentType))
        {
            var text = value is JsonValue && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();

            if (string.IsNullOrWhiteSpace(text))
            {
                changes.Add((field, name, null));

                continue;
            }

            if (await LocalTimeArguments.ReadAsync(services.GetRequiredService<ILocalClock>(), text) is not { } utc)
            {
                return $"Nothing was saved: {label} takes a date and time in the site's time zone as yyyy-MM-ddTHH:mm, such as 2027-01-15T18:00 for January 15 at 6 PM. '{text}' is none.";
            }

            changes.Add((field, name, utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
        }

        foreach (var (field, name, value) in changes)
        {
            field[name] = value;
        }

        return null;
    }

    /// <summary>
    /// Changes the stored UTC times of a content item that is shown to a model to local times with their offset.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="item">The JSON of the content item, which is only shown.</param>
    /// <param name="contentType">The content type of the content item.</param>
    public static async Task ToLocalAsync(IServiceProvider services, JsonObject item, string contentType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(item);

        var localClock = services.GetService<ILocalClock>();
        var changes = new List<(JsonObject Field, string Name, string Value)>();

        if (localClock is null)
        {
            return;
        }

        await foreach (var (field, name, value, _) in FindAsync(services, item, contentType))
        {
            if (DateTime.TryParse(value.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc) && utc.Year is > 1 and < 9999)
            {
                changes.Add((field, name, await AgentToolResults.ToLocalAsync(localClock, utc)));
            }
        }

        foreach (var (field, name, value) in changes)
        {
            field[name] = value;
        }
    }

    private static async IAsyncEnumerable<(JsonObject Field, string Name, JsonNode Value, string Label)> FindAsync(IServiceProvider services, JsonObject item, string contentType)
    {
        if (services.GetService<IContentDefinitionManager>() is not { } contentDefinitionManager)
        {
            yield break;
        }

        var items = ContentItemEditAuthorization.GetNestedItems(item)
            .Select(nested => (Item: nested, ContentType: ContentItemEditAuthorization.GetString(nested, nameof(ContentItem.ContentType))))
            .Prepend((Item: item, ContentType: contentType))
            .ToArray();

        foreach (var (current, typeName) in items)
        {
            var definition = string.IsNullOrEmpty(typeName) ? null : await contentDefinitionManager.GetTypeDefinitionAsync(typeName);

            foreach (var part in definition?.Parts ?? [])
            {
                if (Get(current, part.Name).Value is not JsonObject partContent)
                {
                    continue;
                }

                foreach (var field in part.PartDefinition?.Fields ?? [])
                {
                    if (field.FieldDefinition?.Name == FieldTypeName &&
                        Get(partContent, field.Name).Value is JsonObject fieldContent &&
                        Get(fieldContent, ValueName) is { Value: { } value } found)
                    {
                        yield return (fieldContent, found.Key, value, $"{field.Name} of {part.Name}");
                    }
                }
            }
        }
    }

    // Orchard Core reads the names whatever their case.
    private static KeyValuePair<string, JsonNode> Get(JsonObject value, string name)
        => value.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase));
}
