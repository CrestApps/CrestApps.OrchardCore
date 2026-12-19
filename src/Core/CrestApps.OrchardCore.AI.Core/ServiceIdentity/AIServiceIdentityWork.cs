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
    /// <summary>
    /// Gets the post-session work of a profile.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetPostSessionWork(AIProfile profile)
        => profile is null ? string.Empty : JsonSerializer.Serialize(profile.GetSettings<AIProfilePostSessionSettings>() ?? new());

    /// <summary>
    /// Gets the post-session work of a template.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <returns>A text that changes when the work changes.</returns>
    public static string GetPostSessionWork(AIProfileTemplate template)
        => template is null ? string.Empty : JsonSerializer.Serialize(template.GetOrCreate<AIProfilePostSessionSettings>());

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
        copy.Remove(roleNameProperty);

        return copy.ToJsonString();
    }
}

/// <summary>
/// Remembers, for one request, the work of each record before the editors change it, so the role editor, which runs
/// last, can tell whether the person changed the work that runs as the role.
/// </summary>
public sealed class AIServiceIdentityWorkSnapshots
{
    private readonly Dictionary<object, string> _before = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Remembers the work of a record before the editors change it.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="work">Its work.</param>
    public void Remember(object record, string work)
    {
        ArgumentNullException.ThrowIfNull(record);

        _before.TryAdd(record, work ?? string.Empty);
    }

    /// <summary>
    /// Determines whether the work of a record changed since it was remembered.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="work">Its work now.</param>
    /// <returns><see langword="true"/> when it changed; <see langword="false"/> when it didn't or was not remembered.</returns>
    public bool HasChanged(object record, string work)
        => record is not null &&
            _before.TryGetValue(record, out var before) &&
            !string.Equals(before, work ?? string.Empty, StringComparison.Ordinal);
}
