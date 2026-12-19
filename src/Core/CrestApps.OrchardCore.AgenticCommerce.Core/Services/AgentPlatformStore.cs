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
    public async Task<AgentPlatform> FindByProfileUrlAsync(string profileUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileUrl);

        var canonical = AgentProfileUrls.Canonicalize(profileUrl) ?? profileUrl;
        var platform = await Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.ProfileUrl == canonical || index.ProfileUrl == profileUrl, collection: AgenticCommerceStorage.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (platform is not null)
        {
            return platform;
        }

        // A variant of a registered address (another case, a query, a fragment), or an address saved before addresses
        // were saved canonical: the stores keep few platforms, so they are compared in memory.
        var platforms = await Session.Query<AgentPlatform, AgentPlatformIndex>(index => index.ProfileUrl != null, collection: AgenticCommerceStorage.CollectionName)
            .ListAsync(cancellationToken);

        return AgentProfileUrls.FindMatch(platforms, profileUrl);
    }
}
