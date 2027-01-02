using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Stores agent platforms in YesSql.
/// </summary>
public sealed class AgentPlatformStore : DocumentCatalog<AgentPlatform, AgentPlatformIndex>, IAgentPlatformStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgentPlatformStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public AgentPlatformStore(ISession session)
        : base(session)
    {
        CollectionName = AgenticCommerceStorage.CollectionName;
    }

    /// <inheritdoc />
    public Task<AgentPlatform> FindByApiKeyHashAsync(string apiKeyHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKeyHash);

        return Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.ApiKeyHash == apiKeyHash, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<AgentPlatform> FindByClientIdAsync(string clientId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientId);

        return Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.OAuthClientId == clientId, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<AgentPlatform> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileUrl);

        return Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.ProfileUrl == profileUrl, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<AgentPlatform> FindByProfileHostAsync(string host, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        // The index keeps each profile's host in the same form (punycode, lower case, no trailing dot, which names the
        // same host and HttpClient fetches alike), so a profile saved with capitals or in Unicode is found on every
        // database, and another host that contains this one never matches.
        host = AgentPlatformAddress.NormalizeHost(host);

        if (host.Length == 0)
        {
            return null;
        }

        if (await Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.ProfileHost == host, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken) is { } platform)
        {
            return platform;
        }

        // A platform an upgraded site has not indexed again yet has its profile's address in the index, but not its host.
        var withoutHost = await Session.QueryIndex<AgentPlatformIndex>(index => index.ProfileUrl != null && index.ProfileHost == null, AgenticCommerceStorage.CollectionName)
            .ListAsync(cancellationToken);

        return withoutHost.FirstOrDefault(index => AgentPlatformAddress.GetHost(index.ProfileUrl) == host) is { } found
            ? await FindByIdAsync(found.ItemId, cancellationToken)
            : null;
    }
}
