using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// The signed-in agent's own live interaction, which the self-service call tools act on, as the agent workspace does:
/// the interaction the agent's profile is on now. A tool never takes an interaction id, so it can only reach the
/// caller's own call.
/// </summary>
internal static class MyContactCenterCall
{
    /// <summary>
    /// Finds the caller's agent profile and their active interaction.
    /// </summary>
    /// <returns>The interaction, or the sentence that says why there is none.</returns>
    public static async Task<(AgentProfile Agent, Interaction Interaction, string Error)> FindAsync(IServiceProvider services, string userId, CancellationToken cancellationToken)
    {
        var agent = string.IsNullOrEmpty(userId)
            ? null
            : await services.GetRequiredService<IAgentProfileManager>().FindByUserIdAsync(userId, cancellationToken);

        if (agent is null)
        {
            return (null, null, "you have no contact center agent profile, so you have no contact center call.");
        }

        var interaction = await services.GetRequiredService<IInteractionManager>().FindActiveByAgentAsync(agent.ItemId, cancellationToken);

        return interaction is null
            ? (agent, null, "you are not on a contact center call right now.")
            : (agent, interaction, null);
    }
}
