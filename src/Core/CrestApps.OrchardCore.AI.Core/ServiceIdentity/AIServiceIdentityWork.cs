using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Describes the work that runs as a chosen role, so a save can tell whether it changed: the post-session tasks and tools
/// of a profile or a template, and the settings of a workflow AI task.
/// </summary>
public static class AIServiceIdentityWork
{
    // What a profile save may change without changing what the profile does: its names, texts for people, timestamps,
    // owner and version history.
    private static readonly HashSet<string> _notProfileWork = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(AIProfile.Name),
        nameof(AIProfile.DisplayText),
        nameof(AIProfile.Description),
        nameof(AIProfile.WelcomeMessage),
        nameof(AIProfile.TitleType),
        nameof(AIProfile.CreatedUtc),
        nameof(AIProfile.ModifiedUtc),
        nameof(AIProfile.OwnerId),
        nameof(AIProfile.Author),
    };

    /// <summary>
    /// Gets the post-session work of a profile: its post-session tasks and tools, and the deployments they run on.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetPostSessionWork(AIProfile profile)
        => profile is null
            ? string.Empty
            : JsonSerializer.Serialize(new
            {
                Settings = profile.GetSettings<AIProfilePostSessionSettings>() ?? new(),
                profile.ChatDeploymentName,
                profile.UtilityDeploymentName,
            });

    /// <summary>
    /// Gets the post-session work of a template: its post-session tasks and tools, and the deployments they run on.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetPostSessionWork(AIProfileTemplate template)
    {
        if (template is null)
        {
            return string.Empty;
        }

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        return JsonSerializer.Serialize(new
        {
            Settings = template.GetOrCreate<AIProfilePostSessionSettings>(),
            metadata.ChatDeploymentName,
            metadata.UtilityDeploymentName,
        });
    }

    /// <summary>
    /// Gets everything a workflow AI task runs when it runs a profile: its tools, tool instances, agents, connections,
    /// instructions, deployments and settings, and the description of an agent; not its names, other texts for people, owner or version history.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetProfileWork(AIProfile profile)
    {
        // Serialized as the store and the editors' metadata are, so a value an editor put back unchanged as a typed object
        // reads the same as the one loaded from the store: enums as names, no null members.
        if (profile is null || JsonSerializer.SerializeToNode(profile, ExtensibleEntityExtensions.JsonSerializerOptions) is not JsonObject node)
        {
            return string.Empty;
        }

        foreach (var key in node.Select(property => property.Key).Where(key => _notProfileWork.Contains(key) && !IsReadByTheModel(profile, key)).ToList())
        {
            node.Remove(key);
        }

        if (node[nameof(AIProfile.Properties)] is JsonObject properties)
        {
            foreach (var key in properties.Select(property => property.Key).Where(key => string.Equals(key, nameof(AIProfileVersionMetadata), StringComparison.OrdinalIgnoreCase)).ToList())
            {
                properties.Remove(key);
            }
        }

        // A typed value and the same value read back as JSON may list their properties in another order, and a stored
        // document may still carry null members.
        return Canonical(node).ToJsonString();
    }

    // The work that may invoke an agent offers it to the model with its description, which tells the model when to use it.
    private static bool IsReadByTheModel(AIProfile profile, string key)
        => profile.Type == AIProfileType.Agent && string.Equals(key, nameof(AIProfile.Description), StringComparison.OrdinalIgnoreCase);

    internal static JsonNode Canonical(JsonNode node, bool dropEmpty = false)
        => node switch
        {
            JsonObject obj => new JsonObject(obj
                .Where(property => property.Value is not null)
                .OrderBy(property => property.Key, StringComparer.OrdinalIgnoreCase)
                .Select(property => KeyValuePair.Create(property.Key, Canonical(property.Value, dropEmpty)))
                .Where(property => !dropEmpty || !IsEmpty(property.Value))),
            JsonArray array => new JsonArray([.. array.Select(item => Canonical(item, dropEmpty))]),
            null => null,
            _ => node.DeepClone(),
        };

    private static bool IsEmpty(JsonNode node)
        => node switch
        {
            JsonObject obj => obj.Count == 0,
            JsonArray array => array.Count == 0,
            JsonValue value => value.TryGetValue<string>(out var text) && string.IsNullOrWhiteSpace(text) ||
                value.TryGetValue<bool>(out var flag) && !flag ||
                value.TryGetValue<double>(out var number) && number == 0,
            _ => true,
        };

    /// <summary>
    /// Gets the work of a workflow AI task: every setting but the role it runs as.
    /// </summary>
    /// <param name="properties">The task's properties.</param>
    /// <param name="roleNameProperty">The name of the role property.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetTaskWork(JsonObject properties, string roleNameProperty)
    {
        if (properties is null)
        {
            return string.Empty;
        }

        var copy = properties.DeepClone().AsObject();
        AIServiceIdentityWorkflows.Remove(copy, roleNameProperty);

        return copy.ToJsonString();
    }
}

/// <summary>
/// Remembers, for one request, the work of each record before the editors change it, so the role editor, which runs
/// last, can tell whether the person changed the work that runs as the role.
/// </summary>
public sealed class AIServiceIdentityWorkSnapshots
{
    private readonly Dictionary<object, Dictionary<string, string>> _before = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Remembers the work of a record before the editors change it.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="work">Its work.</param>
    /// <param name="kind">Which work of the record, when one record has several kinds, such as a profile's post-session
    /// work and the work workflows run.</param>
    public void Remember(object record, string work, string kind = null)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (!_before.TryGetValue(record, out var kinds))
        {
            kinds = new Dictionary<string, string>(StringComparer.Ordinal);
            _before[record] = kinds;
        }

        kinds.TryAdd(kind ?? string.Empty, work ?? string.Empty);
    }

    /// <summary>
    /// Gets what was remembered of a record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="kind">Which work of the record.</param>
    /// <returns>What was remembered, or <see langword="null"/> when nothing was.</returns>
    public string GetRemembered(object record, string kind = null)
        => record is not null &&
            _before.TryGetValue(record, out var kinds) &&
            kinds.TryGetValue(kind ?? string.Empty, out var before)
            ? before
            : null;

    /// <summary>
    /// Determines whether the work of a record changed since it was remembered.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="work">Its work now.</param>
    /// <param name="kind">Which work of the record.</param>
    /// <returns><see langword="true"/> when it changed; <see langword="false"/> when it didn't or was not remembered.</returns>
    public bool HasChanged(object record, string work, string kind = null)
        => record is not null &&
            _before.TryGetValue(record, out var kinds) &&
            kinds.TryGetValue(kind ?? string.Empty, out var before) &&
            !string.Equals(before, work ?? string.Empty, StringComparison.Ordinal);
}
