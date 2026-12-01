using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Reads every place an AI profile names the tools it runs, so the checks made when a profile is saved (who may give
/// it a tool, and who can then use the tool) see the same tools the package runs.
/// </summary>
public static class AIProfileToolNames
{
    /// <summary>
    /// The older settings key the package reads a profile's tools from when the profile has none of its own.
    /// </summary>
    public const string LegacyFunctionInvocationKey = "AIProfileFunctionInvocationMetadata";

    private static readonly JsonSerializerOptions _caseInsensitiveJson = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// Gets the tools the profile runs during a conversation: its own tools and those of the older settings key.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The tool names, possibly repeated.</returns>
    public static IEnumerable<string> Session(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return (profile.GetOrCreate<FunctionInvocationMetadata>().Names ?? []).Concat(Legacy(profile));
    }

    /// <summary>
    /// Gets the tools the profile runs once a conversation ends: those of its post-session settings and of each
    /// post-session task.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The tool names, possibly repeated.</returns>
    public static IEnumerable<string> PostSession(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var settings = profile.GetSettings<AIProfilePostSessionSettings>();

        return (settings?.ToolNames ?? []).Concat(settings?.PostSessionTasks?.SelectMany(task => task?.ToolNames ?? []) ?? []);
    }

    /// <summary>
    /// Gets the tool instances the profile runs once a conversation ends: those of its post-session settings and of each
    /// post-session task.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The tool instance names, possibly repeated.</returns>
    public static IEnumerable<string> PostSessionInstances(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var settings = profile.GetSettings<AIProfilePostSessionSettings>();

        return (settings?.ToolInstanceNames ?? []).Concat(settings?.PostSessionTasks?.SelectMany(task => task?.ToolInstanceNames ?? []) ?? []);
    }

    /// <summary>
    /// Gets every tool the profile runs, during a conversation and after it.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The tool names, each once, ignoring case.</returns>
    public static IReadOnlyList<string> All(AIProfile profile)
        => Session(profile)
            .Concat(PostSession(profile))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    // The package reads the tools of a profile that has none from this older settings key. It is read here in any case
    // and without regard to the case of its members, so the checks cover whatever the package could read.
    private static IEnumerable<string> Legacy(AIProfile profile)
    {
        foreach (var (key, value) in profile.Settings ?? new Dictionary<string, object>())
        {
            if (!string.Equals(key, LegacyFunctionInvocationKey, StringComparison.OrdinalIgnoreCase) || value is null)
            {
                continue;
            }

            FunctionInvocationMetadata metadata;

            try
            {
                metadata = JsonSerializer.Deserialize<FunctionInvocationMetadata>(JsonSerializer.Serialize(value), _caseInsensitiveJson);
            }
            catch (JsonException)
            {
                continue;
            }

            foreach (var name in metadata?.Names ?? [])
            {
                yield return name;
            }
        }
    }
}
