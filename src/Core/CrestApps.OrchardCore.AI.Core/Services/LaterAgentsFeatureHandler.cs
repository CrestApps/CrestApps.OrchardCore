using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Gives a profile the agents its template announced once a feature that brings them is turned on, such as the one that
/// works with workflows to a profile that builds sites and turns Workflows on itself.
/// </summary>
/// <remarks>
/// A person in a chat is only offered an agent its own rule lets them use, so nobody gains access by it. A profile that
/// runs as a role has no such person, so it keeps waiting until someone who may adds the agent.
/// </remarks>
public sealed class LaterAgentsFeatureHandler : FeatureEventHandler
{
    private readonly IAIProfileManager _profileManager;

    private bool _isDone;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaterAgentsFeatureHandler"/> class.
    /// </summary>
    /// <param name="profileManager">The AI profile manager.</param>
    public LaterAgentsFeatureHandler(IAIProfileManager profileManager)
    {
        _profileManager = profileManager;
    }

    /// <inheritdoc/>
    public override Task InstalledAsync(IFeatureInfo feature)
    {
        // A site that only gets AI now has no profile yet, nor the tables of one: its migrations run after this.
        _isDone |= feature.Id == AIFeatureIds.Area;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task EnabledAsync(IFeatureInfo feature)
    {
        // Called for each feature that was turned on, when all of them are.
        if (_isDone)
        {
            return;
        }

        _isDone = true;

        var waiting = (await _profileManager.GetAllAsync() ?? [])
            .Where(profile => profile.TryGet<LaterAgentsMetadata>(out var later) && later.Names is { Length: > 0 } &&
                string.IsNullOrEmpty(profile.GetSettings<AIServiceIdentitySettings>()?.RoleName))
            .ToArray();

        if (waiting.Length == 0)
        {
            return;
        }

        var known = (await _profileManager.GetAsync(AIProfileType.Agent) ?? []).Select(agent => agent.Name).ToArray();

        foreach (var profile in waiting)
        {
            var later = profile.GetOrCreate<LaterAgentsMetadata>();
            var joining = known.Intersect(later.Names, StringComparer.OrdinalIgnoreCase).ToArray();

            if (joining.Length == 0)
            {
                continue;
            }

            var agents = profile.GetOrCreate<AgentInvocationMetadata>();
            agents.Names = [.. (agents.Names ?? []).Union(joining, StringComparer.OrdinalIgnoreCase)];
            later.Names = [.. later.Names.Except(joining, StringComparer.OrdinalIgnoreCase)];
            profile.Put(agents);
            profile.Put(later);

            await _profileManager.UpdateAsync(profile);
        }
    }
}
