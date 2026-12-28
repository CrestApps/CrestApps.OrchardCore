using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// An agent the A2A host exposes is in front of every A2A client the host lets in: anyone when the host has no
/// authentication, and the clients that hold the settings key with API key authentication. With OpenID, the callers are
/// people with an access token, so it is not counted.
/// </summary>
internal sealed class A2AHostAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly ISiteService _siteService;
    private readonly IOptions<A2AHostOptions> _options;

    public A2AHostAIProfileReachProvider(ISiteService siteService, IOptions<A2AHostOptions> options)
    {
        _siteService = siteService;
        _options = options;
    }

    public async Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        if (profile?.Type != AIProfileType.Agent || !A2AExposedAgents.IsExposed(await _siteService.GetSettingsAsync<A2AHostSettings>(), profile))
        {
            return [];
        }

        return _options.Value.AuthenticationType switch
        {
            A2AHostAuthenticationType.None => ["the A2A host exposes it to anyone, without authentication"],
            A2AHostAuthenticationType.ApiKey => ["the A2A host exposes it to the clients that hold its settings key"],
            _ => [],
        };
    }
}
