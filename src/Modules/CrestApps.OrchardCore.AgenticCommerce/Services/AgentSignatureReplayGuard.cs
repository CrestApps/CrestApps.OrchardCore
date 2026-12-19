using Microsoft.Extensions.Caching.Distributed;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.AgenticCommerce.Services;

/// <summary>
/// Remembers verified request signatures with the request they first came with, so a signature is accepted again only
/// with that same request (a retry). UCP and ACP both use it.
/// </summary>
/// <remarks>
/// The check and the record are made under the tenant's <see cref="IDistributedLock"/> and kept in its
/// <see cref="IDistributedCache"/>, which have no atomic "add if absent". On one server the local lock and the memory
/// cache are enough. In a farm, turn on Orchard Core's Redis lock and Redis cache features, so every server takes the same
/// lock and reads the same signatures; otherwise two servers could each accept a signature once.
/// </remarks>
public sealed class AgentSignatureReplayGuard
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(10);

    private readonly IDistributedCache _cache;
    private readonly IDistributedLock _distributedLock;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentSignatureReplayGuard"/> class.
    /// </summary>
    /// <param name="cache">The distributed cache the signatures are kept in.</param>
    /// <param name="distributedLock">The lock that keeps two requests with one signature apart.</param>
    /// <param name="shellSettings">The tenant.</param>
    public AgentSignatureReplayGuard(IDistributedCache cache, IDistributedLock distributedLock, ShellSettings shellSettings)
    {
        _cache = cache;
        _distributedLock = distributedLock;
        _shellSettings = shellSettings;
    }

    /// <summary>
    /// Records a verified signature with the request it came with, or tells that it already came with another request,
    /// or that another request with it is being checked.
    /// </summary>
    /// <param name="signatureKey">What identifies the signature, such as the platform, its key and the signature's id.</param>
    /// <param name="target">What identifies the request.</param>
    /// <param name="lifetime">How long the signature is remembered.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<AgentSignatureUse> TryUseAsync(string signatureKey, string target, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(signatureKey);

        var key = $"agent-signature|{_shellSettings?.Name}|{signatureKey}";
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(key, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return AgentSignatureUse.Busy;
        }

        await using (locker)
        {
            var first = await _cache.GetStringAsync(key, cancellationToken);

            if (first is not null)
            {
                return string.Equals(first, target, StringComparison.Ordinal) ? AgentSignatureUse.Accepted : AgentSignatureUse.UsedElsewhere;
            }

            await _cache.SetStringAsync(key, target ?? string.Empty, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = lifetime,
            }, cancellationToken);

            return AgentSignatureUse.Accepted;
        }
    }
}
