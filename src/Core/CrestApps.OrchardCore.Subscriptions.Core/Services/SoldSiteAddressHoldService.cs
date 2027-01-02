using CrestApps.OrchardCore.Subscriptions.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Documents;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Keeps the held addresses in one document, which one checkout at a time changes.
/// </summary>
public sealed class SoldSiteAddressHoldService : ISoldSiteAddressHoldService
{
    private const string LockKey = "SOLD_SITE_ADDRESS_HOLDS";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    // Long enough for a bank's approval page, and short enough that an abandoned payment gives the address back soon.
    private static readonly TimeSpan _holdTime = TimeSpan.FromMinutes(30);

    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSiteAddressHoldService"/> class.
    /// </summary>
    /// <param name="distributedLock">The lock that lets one checkout at a time take an address.</param>
    /// <param name="clock">The clock.</param>
    public SoldSiteAddressHoldService(IDistributedLock distributedLock, IClock clock)
    {
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<bool?> TryHoldAsync(string sessionId, string ownerId, TenantPurchaseRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        ArgumentNullException.ThrowIfNull(request);

        var addresses = GetAddresses(request);

        if (addresses.Length == 0)
        {
            return true;
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;
        var isHeld = false;

        // Its own scope, so the hold is saved before the lock is let go.
        await ShellScope.UsingChildScopeAsync(async scope =>
        {
            var documents = scope.ServiceProvider.GetRequiredService<IDocumentManager<SoldSiteAddressHolds>>();
            var document = await documents.GetOrCreateMutableAsync();

            isHeld = TryHold(document, sessionId, ownerId, addresses, _clock.UtcNow);

            if (isHeld)
            {
                await documents.UpdateAsync(document);
            }
        });

        return isHeld;
    }

    internal static bool TryHold(SoldSiteAddressHolds document, string sessionId, string ownerId, string[] addresses, DateTime now)
    {
        foreach (var ended in document.Holds.Where(hold => hold.Value.ExpiresUtc <= now).Select(hold => hold.Key).ToArray())
        {
            document.Holds.Remove(ended);
        }

        if (document.Holds.Any(hold =>
            hold.Key != sessionId &&
            (string.IsNullOrEmpty(ownerId) || !string.Equals(hold.Value.OwnerId, ownerId, StringComparison.Ordinal)) &&
            hold.Value.Addresses.Intersect(addresses, StringComparer.OrdinalIgnoreCase).Any()))
        {
            return false;
        }

        document.Holds[sessionId] = new SoldSiteAddressHold { Addresses = addresses, OwnerId = ownerId, ExpiresUtc = now + _holdTime };

        return true;
    }

    // A name, a prefix and a domain never look alike: a prefix starts with a slash, and a name has no dot.
    private static string[] GetAddresses(TenantPurchaseRequest request)
    {
        var addresses = new List<string>();

        if (!string.IsNullOrWhiteSpace(request.TenantName))
        {
            addresses.Add(request.TenantName.Trim());
        }

        if (!string.IsNullOrWhiteSpace(request.Prefix) && request.Domains is not { Length: > 0 })
        {
            addresses.Add("/" + request.Prefix.Trim().Trim('/'));
        }

        addresses.AddRange((request.Domains ?? []).Where(domain => !string.IsNullOrWhiteSpace(domain)).Select(domain => domain.Trim()));

        return [.. addresses];
    }
}
