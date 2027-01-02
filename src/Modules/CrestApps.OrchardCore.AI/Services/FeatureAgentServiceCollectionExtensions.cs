using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Completions;
using CrestApps.OrchardCore.AI.Handlers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Registers what the agents the enabled features add need on a site.
/// </summary>
internal static class FeatureAgentServiceCollectionExtensions
{
    // The rules every code-defined agent follows, in this site's words: a tool the agent lacks may be another agent's, or
    // belong to a feature that is turned off. Only the assistant that asked can tell, so the agent doesn't say it can't be done.
    private const string SharedInstructions =
        "How you work:\n" +
        "- Look things up with your tools before you change them, and use the ids they return. Never guess an id or a name.\n" +
        "- Do only what the job asks. When it leaves out something you need and your tools can't find it, say what is missing instead of guessing.\n" +
        "- When part of the job needs a tool you don't have, do the rest, and say that you have no tool for that part: another agent may have it, or its feature may be turned off. Don't say that it can't be done, or that you couldn't retrieve it.\n" +
        "- Some tools ask the person for approval before they run. When a tool says you are not allowed, or that nothing was changed, report that as it is and don't look for a way around it.\n" +
        "- When you are done, say what you changed or found, with names and ids, in a few plain sentences. Never say something was done when a tool said it wasn't.";

    /// <summary>
    /// Adds the permissions of the agents, the check of who may use them, the rules they all follow and today's date. The
    /// agents are listed unchecked on the Capabilities tab and used only by roles with the agent's permission. CrestApps.Core
    /// lists them and gives them every one of their tools when they run.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddFeatureAgents(this IServiceCollection services)
    {
        services
            .AddPermissionProvider<AIAgentPermissionProvider>()
            .AddScoped<IAICompletionContextBuilderHandler, AIAgentAccessCompletionContextBuilderHandler>()
            .AddScoped<IAICompletionContextBuilderHandler, AgentDateCompletionContextBuilderHandler>();
        services.Configure<AIAgentOptions>(options => options.SharedInstructions = SharedInstructions);

        return services;
    }
}
