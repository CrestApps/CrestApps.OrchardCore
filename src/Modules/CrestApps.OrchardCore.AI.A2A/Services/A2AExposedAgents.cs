using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// Gets the agents an A2A caller may see and run: the agents the A2A host settings expose, that the caller may chat with
/// (<see cref="AIPermissions.QueryAnyAIProfile"/>, or the profile's own query permission). The agent card, the
/// well-known card and every run use it.
/// </summary>
internal static class A2AExposedAgents
{
    /// <summary>
    /// Gets the exposed agents the caller may use.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller; a caller who is not signed in gets the Anonymous role's permissions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agents, in the order the profile manager lists them.</returns>
    public static async Task<IReadOnlyList<AIProfile>> GetAsync(IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<A2AHostSettings>();
        var profiles = await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent, cancellationToken);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var caller = user ?? new ClaimsPrincipal(new ClaimsIdentity());
        var agents = new List<AIProfile>();

        foreach (var profile in profiles ?? [])
        {
            if (IsExposed(settings, profile) &&
                await authorizationService.AuthorizeAsync(caller, AIPermissions.QueryAnyAIProfile, profile))
            {
                agents.Add(profile);
            }
        }

        return agents;
    }

    /// <summary>
    /// Determines whether the A2A host settings expose an agent.
    /// </summary>
    /// <param name="settings">The A2A host settings.</param>
    /// <param name="profile">The agent profile.</param>
    /// <returns><see langword="true"/> when the agent is exposed.</returns>
    public static bool IsExposed(A2AHostSettings settings, AIProfile profile)
        => settings is not null &&
            !string.IsNullOrEmpty(profile?.Name) &&
            (settings.ExposeAllAgents || settings.Agents?.Contains(profile.Name, StringComparer.OrdinalIgnoreCase) == true);
}
