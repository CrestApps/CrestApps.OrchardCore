namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Decides whether an endpoint an administrator types for an AI connection, agent, crawler or provider may be saved.
/// </summary>
public interface IAIEndpointPolicy
{
    /// <summary>
    /// Whether the endpoint may be saved: off the site's own network, unless the host allows a private network.
    /// </summary>
    /// <param name="url">The endpoint.</param>
    bool IsAllowed(string url);
}
