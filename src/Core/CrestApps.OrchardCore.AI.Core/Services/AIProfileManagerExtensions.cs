using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Finds AI profiles by name, the agents that features add in code included.
/// </summary>
public static class AIProfileManagerExtensions
{
    /// <summary>
    /// Finds a profile by its technical name, including the agents that enabled features add in code. Those agents are not
    /// stored, so the profile manager's name lookup doesn't find them; only its list of agents has them.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    /// <param name="name">The technical name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile, or <see langword="null"/> when none matches.</returns>
    public static async Task<AIProfile> FindProfileOrAgentByNameAsync(this IAIProfileManager profileManager, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profileManager);

        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var profile = await profileManager.FindByNameAsync(name.Trim(), cancellationToken);

        if (profile is not null)
        {
            return profile;
        }

        var agents = await profileManager.GetAsync(AIProfileType.Agent, cancellationToken) ?? [];

        return agents.FirstOrDefault(agent => string.Equals(agent.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
