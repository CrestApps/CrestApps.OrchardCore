using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Builds the access settings compared by <see cref="AIToolAccessChangeRecorder"/>.
/// </summary>
public static class AIToolAccessSnapshots
{
    /// <summary>
    /// The name of a record's own rule.
    /// </summary>
    public const string Rule = "rule";

    /// <summary>
    /// Gets the snapshot of a caller rule that has no kind: an agent, a prompt or a resource.
    /// </summary>
    /// <param name="settings">The rule; <see langword="null"/> when none is set.</param>
    /// <param name="resource">The record.</param>
    /// <returns>The snapshot, or <see langword="null"/> when no rule is set.</returns>
    public static AIToolAccessSnapshot? ForCallers(AIToolCallerSettings settings, AIToolAccessResource resource)
        => settings is null
            ? null
            : new AIToolAccessSnapshot(
                AIToolAccessChangeRecorder.ToJson(settings),
                new AIToolAccessLevel(settings.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(settings, resource)),
                GetBaseline(resource));

    /// <summary>
    /// Gets the snapshot of a tool instance's rule.
    /// </summary>
    /// <param name="settings">The rule; <see langword="null"/> when none is set.</param>
    /// <param name="resource">The tool instance.</param>
    /// <returns>The snapshot, or <see langword="null"/> when no rule is set.</returns>
    public static AIToolAccessSnapshot? ForToolInstance(AIToolInstanceAccessMetadata settings, AIToolAccessResource resource)
        => settings is null
            ? null
            : new AIToolAccessSnapshot(
                AIToolAccessChangeRecorder.ToJson(settings),
                new AIToolAccessLevel(settings.Callers, settings.Kind, settings.RequiresApproval || settings.Kind.RequiresApproval(), AIToolAccessRuleEditor.GetCallerPermissions(settings, resource)),
                GetBaseline(resource));

    /// <summary>
    /// Gets the snapshot of a connection's own rule.
    /// </summary>
    /// <param name="settings">The rule; <see langword="null"/> when none is set.</param>
    /// <param name="resource">The connection.</param>
    /// <returns>The snapshot, or <see langword="null"/> when no rule is set.</returns>
    public static AIToolAccessSnapshot? ForConnection(AIToolConnectionAccessSettings settings, AIToolAccessResource resource)
        => settings is null
            ? null
            : new AIToolAccessSnapshot(
                AIToolAccessChangeRecorder.ToJson(new AIToolConnectionAccessSettings
                {
                    Callers = settings.Callers,
                    Permissions = settings.Permissions,
                    Kind = settings.Kind,
                    RequiresApproval = settings.RequiresApproval,
                }),
                AIToolAccessRuleEditor.GetConnectionLevel(settings, resource),
                AIToolAccessRuleEditor.GetConnectionLevel(new AIToolConnectionAccessSettings(), resource));

    /// <summary>
    /// Gets the snapshot of a list a change can widen, such as roles or accepted tools: gaining an entry loosens it.
    /// </summary>
    /// <param name="value">The list or map; <see langword="null"/> or empty when none is set.</param>
    /// <returns>The snapshot, or <see langword="null"/> when the list is empty.</returns>
    public static AIToolAccessSnapshot? ForEntries(object value)
    {
        var json = AIToolAccessChangeRecorder.ToJson(value);

        return string.IsNullOrEmpty(json) || json is "[]" or "{}"
            ? null
            : new AIToolAccessSnapshot(json, Loosens: AIToolAccessChangeRecorder.GainsEntries);
    }

    /// <summary>
    /// Creates the snapshot of a list that restricts only when it has entries, such as allowed hosts, where an empty list
    /// means no check: clearing it, or adding an entry to a list that has some, lets more in; adding the first entry
    /// does not.
    /// </summary>
    /// <param name="value">The entries.</param>
    /// <returns>The snapshot, or <see langword="null"/> for no entries.</returns>
    public static AIToolAccessSnapshot? ForRestrictingEntries(object value)
        => ForEntries(value) is { } snapshot
            ? snapshot with { Loosens = RestrictingEntriesLoosen }
            : null;

    /// <summary>
    /// Creates the snapshot of an expiry: moving it later, or removing it, lets more in.
    /// </summary>
    /// <param name="expiresUtc">The expiry.</param>
    /// <returns>The snapshot, or <see langword="null"/> for no expiry.</returns>
    public static AIToolAccessSnapshot? ForExpiry(DateTime? expiresUtc)
        => ForValue(expiresUtc?.ToString("O", CultureInfo.InvariantCulture), ExpiryLoosens);

    internal static bool RestrictingEntriesLoosen(string before, string after)
        => !string.IsNullOrEmpty(before) && (string.IsNullOrEmpty(after) || AIToolAccessChangeRecorder.GainsEntries(before, after));

    internal static bool ExpiryLoosens(string before, string after)
    {
        if (string.IsNullOrEmpty(before))
        {
            // A first expiry restricts.
            return false;
        }

        if (string.IsNullOrEmpty(after))
        {
            return true;
        }

        return TryReadDate(before, out var old) && TryReadDate(after, out var current) && current > old;
    }

    private static bool TryReadDate(string json, out DateTime value)
    {
        value = default;

        try
        {
            return JsonSerializer.Deserialize<string>(json) is { } text &&
                DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Gets the snapshot of a single value, such as a role, where any new value may let in more.
    /// </summary>
    /// <param name="value">The value; <see langword="null"/> or empty when none is set.</param>
    /// <param name="loosens">Decides from the before and after values whether a change loosens; by default any new value does.</param>
    /// <returns>The snapshot, or <see langword="null"/> when no value is set.</returns>
    public static AIToolAccessSnapshot? ForValue(string value, Func<string, string, bool> loosens = null)
        => string.IsNullOrEmpty(value)
            ? null
            : new AIToolAccessSnapshot(AIToolAccessChangeRecorder.ToJson(value), Loosens: loosens ?? ((_, after) => after is not null));

    /// <summary>
    /// Adds a snapshot to a record's settings when it is set.
    /// </summary>
    /// <param name="settings">The record's settings.</param>
    /// <param name="name">The setting's name.</param>
    /// <param name="snapshot">The snapshot.</param>
    public static void Add(Dictionary<string, AIToolAccessSnapshot> settings, string name, AIToolAccessSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (snapshot is { } value)
        {
            settings[name] = value;
        }
    }

    private static AIToolAccessLevel GetBaseline(AIToolAccessResource resource)
        => new(AIToolCallers.Default, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(AIToolCallers.Default, [], resource));
}
