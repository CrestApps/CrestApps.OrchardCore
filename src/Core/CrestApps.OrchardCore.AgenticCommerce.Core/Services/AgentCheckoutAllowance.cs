using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Whether an agent platform may open another checkout or cart.
/// </summary>
public static class AgentCheckoutAllowance
{
    /// <summary>
    /// The part of the allowance the unregistered platforms of one origin may hold, and one shopper of the store's own
    /// assistant: one in this many.
    /// </summary>
    public const int UnregisteredOriginShare = 10;

    // The least one shopper of the store's own assistant may have open, when the allowance itself isn't lower: somebody who
    // changes their mind starts another checkout.
    private const int MinimumShopperShare = 10;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Counts a platform's open checkouts and carts under the lock its allowance is kept with, and keeps the lock until
    /// the returned value is disposed. Without it the count and the new record are not one step: parallel requests all
    /// count the same open checkouts and all open one more. Hold it only to count, create the new checkout or cart and
    /// commit it: do the pricing and setup before. Unregistered platforms share one allowance, so they share one lock.
    /// </summary>
    /// <param name="store">The agent checkout store.</param>
    /// <param name="distributedLock">The lock service.</param>
    /// <param name="context">Who asks, as for <see cref="IsFullAsync"/>.</param>
    /// <param name="settings">The agentic commerce settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held allowance, or one that is <see cref="AgentCheckoutAllowanceLock.IsBusy"/> when the lock could not
    /// be taken in time.</returns>
    public static async Task<AgentCheckoutAllowanceLock> EnterAllowanceAsync(this IAgentCheckoutStore store, IDistributedLock distributedLock, AgentCheckoutContext context, AgenticCommerceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.PlatformId);

        var (locker, locked) = await distributedLock.TryAcquireLockAsync(GetLockKey(context.PlatformId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new AgentCheckoutAllowanceLock(null, isFull: false);
        }

        try
        {
            return new AgentCheckoutAllowanceLock(locker, await store.IsFullAsync(context, settings, cancellationToken));
        }
        catch
        {
            await locker.DisposeAsync();

            throw;
        }
    }

    /// <summary>
    /// Returns the name of the lock a platform's allowance is counted under.
    /// </summary>
    /// <param name="platformId">The platform.</param>
    public static string GetLockKey(string platformId)
        => "agent-checkout-allowance:" + (platformId.StartsWith(AgentPlatform.UnregisteredIdPrefix, StringComparison.Ordinal)
            ? AgentPlatform.UnregisteredIdPrefix
            : platformId);

    /// <summary>
    /// Returns the key the checkouts of one shopper of the store's own assistant are counted by, as long as an origin's
    /// (<see cref="AgentPlatformAddress.OriginKeyLength"/>), or <see langword="null"/> for any other platform and for a
    /// shopper who can't be told apart from the others.
    /// </summary>
    /// <param name="context">Who asks. The assistant names the shopper in <see cref="AgentCheckoutContext.ClientAddress"/>.</param>
    public static string GetShopperKey(AgentCheckoutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return string.Equals(context.Protocol, AgenticCommerceConstants.Protocols.Assistant, StringComparison.Ordinal) && !string.IsNullOrEmpty(context.ClientAddress)
            ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("shopper:" + context.ClientAddress)).AsSpan(0, AgentPlatformAddress.OriginKeyLength / 2))
            : null;
    }

    /// <summary>
    /// Returns whether a platform has as many open checkouts and carts as it may. A registered platform may have
    /// <see cref="AgenticCommerceSettings.MaxOpenCheckoutsPerPlatform"/>. Unregistered platforms may have that many
    /// together, and those whose profiles share an origin a tenth of it, so one caller can't take the whole allowance. Each
    /// shopper of the store's own assistant may have a tenth of it too, and at least ten when the whole is that much, whatever
    /// the others have; those who can't be told apart share one allowance.
    /// </summary>
    /// <param name="store">The agent checkout store.</param>
    /// <param name="context">Who asks: the platform, and for an unregistered one the profile address it signed in with
    /// (<see cref="AgentCheckout.ProfileUrlProperty"/>).</param>
    /// <param name="settings">The agentic commerce settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<bool> IsFullAsync(this IAgentCheckoutStore store, AgentCheckoutContext context, AgenticCommerceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.PlatformId);
        ArgumentNullException.ThrowIfNull(settings);

        var limit = Math.Max(1, settings.MaxOpenCheckoutsPerPlatform);
        var share = Math.Max(1, limit / UnregisteredOriginShare);

        if (GetShopperKey(context) is { } shopper)
        {
            return await store.CountOpenFromSameOriginAsync(shopper, cancellationToken) >= Math.Min(limit, Math.Max(MinimumShopperShare, share));
        }

        if (await store.CountOpenAsync(context.PlatformId, cancellationToken) >= limit)
        {
            return true;
        }

        if (!context.PlatformId.StartsWith(AgentPlatform.UnregisteredIdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        // An unregistered platform is known only by its profile's address; without one there is no share to give it.
        return AgentPlatformAddress.GetOriginKey(context.GetProperty(AgentCheckout.ProfileUrlProperty)) is not { } origin ||
            await store.CountOpenFromSameOriginAsync(origin, cancellationToken) >= share;
    }
}
