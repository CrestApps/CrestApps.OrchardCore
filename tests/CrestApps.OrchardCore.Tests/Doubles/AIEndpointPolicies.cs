using System.Net;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// The endpoint policy for tests that are about something else than where a request may go.
/// </summary>
internal static class AIEndpointPolicies
{
    /// <summary>
    /// The site's own policy, with every host name found at a public address, so a test needs no name server.
    /// </summary>
    public static AIEndpointPolicy PublicHosts { get; } = new(null, Options.Create(new AIEgressOptions()), _ => [IPAddress.Parse("93.184.215.14")]);
}
