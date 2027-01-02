using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;

namespace CrestApps.OrchardCore.AI.Chat.Reports;

/// <summary>
/// The AI profiles the AI chat reports filter by and name their rows after.
/// </summary>
internal static class AIChatReportProfiles
{
    /// <summary>
    /// The name of each chat AI profile by its identifier: its display text, or its technical name without one.
    /// </summary>
    /// <param name="profileStore">The AI profile store.</param>
    /// <returns>The names, by profile identifier.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IAIProfileStore profileStore)
        => (await profileStore.GetByTypeAsync(AIProfileType.Chat))
            .Where(profile => !string.IsNullOrEmpty(profile.ItemId))
            .GroupBy(profile => profile.ItemId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => GetName(group.First()),
                StringComparer.Ordinal);

    /// <summary>
    /// The AI profiles of any type with the given identifiers, by identifier. The agents modules register in code are in no
    /// store, so they are looked up among the agents the site offers.
    /// </summary>
    /// <param name="profileStore">The AI profile store.</param>
    /// <param name="profileManager">The AI profile manager, which knows the agents registered in code.</param>
    /// <param name="profileIds">The identifiers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profiles that exist.</returns>
    public static async Task<Dictionary<string, AIProfile>> GetByIdsAsync(
        IAIProfileStore profileStore,
        IAIProfileManager profileManager,
        IReadOnlyCollection<string> profileIds,
        CancellationToken cancellationToken)
    {
        var profiles = (await profileStore.GetAsync(profileIds, cancellationToken))
            .DistinctBy(profile => profile.ItemId, StringComparer.Ordinal)
            .ToDictionary(profile => profile.ItemId, StringComparer.Ordinal);

        if (profileIds.All(profiles.ContainsKey))
        {
            return profiles;
        }

        foreach (var agent in await profileManager.GetAsync(AIProfileType.Agent, cancellationToken))
        {
            if (!string.IsNullOrEmpty(agent.ItemId))
            {
                profiles.TryAdd(agent.ItemId, agent);
            }
        }

        return profiles;
    }

    /// <summary>
    /// The name of an AI profile: its display text, or its technical name without one.
    /// </summary>
    /// <param name="profile">The AI profile.</param>
    /// <returns>The name.</returns>
    public static string GetName(AIProfile profile)
        => string.IsNullOrWhiteSpace(profile.DisplayText) ? profile.Name : profile.DisplayText;
}
