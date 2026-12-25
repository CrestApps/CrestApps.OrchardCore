namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Host settings for the addresses AI features may reach, bound from the <c>CrestApps:AI:Egress</c> configuration
/// section, which only the host's operator controls.
/// </summary>
public sealed class AIEgressOptions
{
    /// <summary>
    /// The configuration section the options are bound from.
    /// </summary>
    public const string SectionName = "CrestApps:AI:Egress";

    /// <summary>
    /// Gets or sets a value indicating whether AI connections, crawlers and provider endpoints may reach private and
    /// loopback addresses, for a host that runs a local model host (such as Ollama) or local MCP servers on purpose. Off by
    /// default. The cloud metadata addresses (link-local, and the fixed list in
    /// <see cref="EgressNetwork.IsMetadataService"/>) are refused even when on.
    /// </summary>
    public bool AllowPrivateNetwork { get; set; }
}
