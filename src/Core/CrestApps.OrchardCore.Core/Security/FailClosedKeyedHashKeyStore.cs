using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YesSql;
using CoreKeyedHashKeyStore = CrestApps.Core.Security.IKeyedHashKeyStore;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Keeps the key of CrestApps.Core's keyed hashes in the tenant's database, and never replaces it. The key backs lasting
/// data, such as consent hashes and the idempotency key of a one-time coupon, so a key that can't be decrypted, because the
/// data protection keys that protected it are missing, is kept and hashing fails until those keys come back, instead of
/// starting over with a new key that no stored hash matches.
/// </summary>
public sealed class FailClosedKeyedHashKeyStore : CoreKeyedHashKeyStore
{
    private readonly YesSqlKeyedHashKeyStore _store;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FailClosedKeyedHashKeyStore"/> class.
    /// </summary>
    /// <param name="store">The YesSql store, which gives each call a session of its own.</param>
    /// <param name="options">The YesSql store options, whose default collection keeps the key.</param>
    /// <param name="logger">The logger.</param>
    public FailClosedKeyedHashKeyStore(
        IStore store,
        IOptions<YesSqlStoreOptions> options,
        ILogger<FailClosedKeyedHashKeyStore> logger)
    {
        _store = new YesSqlKeyedHashKeyStore(store, options);
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task<string> GetProtectedKeyAsync(CancellationToken cancellationToken = default)
        => _store.GetProtectedKeyAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<string> AddProtectedKeyAsync(string protectedKey, CancellationToken cancellationToken = default)
        => _store.AddProtectedKeyAsync(protectedKey, cancellationToken);

    /// <summary>
    /// Refuses to replace the key: the stored key is kept, so the hashes made with it match again once the data
    /// protection keys that protected it are back.
    /// </summary>
    /// <param name="unreadableProtectedKey">The stored key, which can't be decrypted.</param>
    /// <param name="protectedKey">The new key, which is not kept.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    public Task<string> ReplaceProtectedKeyAsync(string unreadableProtectedKey, string protectedKey, CancellationToken cancellationToken = default)
    {
        _logger.LogCritical(
            "The key of the keyed hashes can't be decrypted, because the data protection keys that protected it are not available. It was kept, not replaced, so hashing fails until those keys are back: restore them, persist them, and share them between instances.");

        throw new InvalidOperationException("The key of the keyed hashes can't be decrypted, and it is never replaced: restore the data protection keys that protected it.");
    }
}
