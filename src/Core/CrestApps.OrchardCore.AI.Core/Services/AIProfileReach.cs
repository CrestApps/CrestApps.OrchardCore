using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Works out whether callers who are not signed in can reach an AI profile, and which of its tools are not safe for them.
/// </summary>
public static class AIProfileReach
{
    /// <summary>
    /// Gets the ways callers who are not signed in can reach a profile, from every registered
    /// <see cref="IAIProfileReachProvider"/>.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="profile">The profile as it is, or as it will be saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A phrase per way in; empty when only signed-in callers with a permission can reach it.</returns>
    public static async Task<List<string>> GetUntrustedReachAsync(IServiceProvider services, AIProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);

        var reasons = new List<string>();

        foreach (var provider in services.GetServices<IAIProfileReachProvider>())
        {
            foreach (var reason in await provider.GetReachAsync(profile, cancellationToken) ?? [])
            {
                if (!string.IsNullOrWhiteSpace(reason) && !reasons.Contains(reason, StringComparer.Ordinal))
                {
                    reasons.Add(reason);
                }
            }
        }

        return reasons;
    }

    /// <summary>
    /// Gets the tools and tool instances of a profile that are not marked safe for callers who are not signed in. A tool
    /// instance declares no rule, so none is.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>A phrase per item, such as "the tool 'disableSiteFeature'"; empty when every one is safe.</returns>
    public static List<string> GetNotSafeForVisitors(AIProfile profile, AIToolDefinitionOptions toolDefinitions)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var items = new List<string>();

        if (profile.TryGet<FunctionInvocationMetadata>(out var functions) && functions.Names is { Length: > 0 } names)
        {
            items.AddRange(names
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => toolDefinitions is null ? name : toolDefinitions.ResolveToolName(name))
                .Where(name => !toolDefinitions.IsSafeForVisitors(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => $"the tool '{name}'"));
        }

        if (profile.TryGet<AIToolInstanceMetadata>(out var instances) && instances.ToolInstanceNames is { Length: > 0 } instanceNames)
        {
            items.AddRange(instanceNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => $"the tool instance '{name}'"));
        }

        return items;
    }
}
