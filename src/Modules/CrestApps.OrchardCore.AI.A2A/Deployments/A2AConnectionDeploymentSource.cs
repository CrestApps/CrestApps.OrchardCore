using System.Text.Json.Nodes;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Recipes;
using CrestApps.OrchardCore.Core.Deployments;

namespace CrestApps.OrchardCore.AI.A2A.Deployments;

/// <summary>
/// Writes the A2A connections to a deployment plan. The credentials are left out, and so are the extra headers, which
/// can hold one; the names of the secrets a connection uses are kept.
/// </summary>
internal sealed class A2AConnectionDeploymentSource : CatalogDeploymentSource<A2AConnectionDeploymentStep, A2AConnection>
{
    private static readonly string[] _credentialMembers =
    [
        nameof(A2AConnectionMetadata.ApiKey),
        nameof(A2AConnectionMetadata.BasicPassword),
        nameof(A2AConnectionMetadata.OAuth2ClientSecret),
        nameof(A2AConnectionMetadata.OAuth2PrivateKey),
        nameof(A2AConnectionMetadata.OAuth2ClientCertificate),
        nameof(A2AConnectionMetadata.OAuth2ClientCertificatePassword),
        nameof(A2AConnectionMetadata.AdditionalHeaders),
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionDeploymentSource"/> class.
    /// </summary>
    /// <param name="manager">The manager of the connections.</param>
    public A2AConnectionDeploymentSource(ICatalogManager<A2AConnection> manager)
        : base(A2AConnectionStep.EntriesName, manager)
    {
    }

    protected override JsonObject Export(A2AConnection entry)
    {
        var node = base.Export(entry);

        if (node[nameof(A2AConnection.Properties)]?[nameof(A2AConnectionMetadata)] is JsonObject metadata)
        {
            foreach (var member in _credentialMembers)
            {
                metadata.Remove(member);
            }

            // The other empty members are left out too: the recipe step takes them as text.
            foreach (var member in metadata.Where(member => member.Value is null).Select(member => member.Key).ToArray())
            {
                metadata.Remove(member);
            }
        }

        return node;
    }
}
