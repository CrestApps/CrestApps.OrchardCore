namespace CrestApps.OrchardCore.AI.Core.Models;

/// <summary>
/// The addresses AI deployments use when they name none, as the providers' own code gives them. The module of a provider
/// with a default address adds it, so leaving the address of a deployment empty and typing the default one are the same
/// server to the checks that keep a stored key with its server.
/// </summary>
public sealed class AIDeploymentAddressOptions
{
    /// <summary>
    /// Gets the default addresses, keyed by the name of the provider's client.
    /// </summary>
    public IDictionary<string, string> DefaultAddresses { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
