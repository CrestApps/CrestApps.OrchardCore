using CrestApps.OrchardCore.AI.Agent.Agents;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Tells which profiles can build a site: the ones with the agents for content types, content and the looks or the structure
/// of the site. Such a profile needs no system message or tools of its own to do it.
/// </summary>
internal static class SiteBuilderAgents
{
    /// <summary>
    /// Gets whether a profile with these agents can build a site.
    /// </summary>
    /// <param name="agentNames">The names of the agents of the profile.</param>
    public static bool CanBuildSite(IReadOnlyCollection<string> agentNames)
    {
        return Has(ContentTypeAgentStartup.AgentName) &&
            Has(ContentAgentStartup.AgentName) &&
            (Has(SiteStructureAgentStartup.AgentName) || Has(ThemeDesignerAgentStartup.AgentName));

        bool Has(string name)
            => agentNames?.Contains(name, StringComparer.OrdinalIgnoreCase) == true;
    }

    /// <summary>
    /// Gets whether an agent changes what visitors see, so its answer comes with what the site has afterwards.
    /// </summary>
    /// <param name="agentName">The name of the agent.</param>
    public static bool ChangesPages(string agentName)
        => agentName is ContentTypeAgentStartup.AgentName or ContentAgentStartup.AgentName or SiteStructureAgentStartup.AgentName or ThemeDesignerAgentStartup.AgentName;
}
