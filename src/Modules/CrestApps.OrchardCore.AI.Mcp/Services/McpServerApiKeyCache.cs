using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Keeps the MCP server's API key, read from the Orchard Core secret that holds it, for a few seconds. Every call that sends
/// a key needs it, and anyone can send one: read for each call, the key would make each of them a request to the secret
/// store, such as an Azure Key Vault, and while the secret is missing, a warning in the log.
/// </summary>
/// <remarks>
/// It is a tenant singleton, so a tenant never sees another's key. Calls that need the key while it is being read wait for
/// that one read.
/// </remarks>
internal sealed class McpServerApiKeyCache
{
    /// <summary>
    /// How long a key read from its secret is used: the time an old key goes on working after its secret is changed or
    /// deleted.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);

    private readonly IClock _clock;

    private Entry _entry;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerApiKeyCache"/> class.
    /// </summary>
    /// <param name="clock">The clock the lifetime is measured with.</param>
    public McpServerApiKeyCache(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Returns the key kept in a secret: the one read less than <see cref="Lifetime"/> ago, or else what
    /// <paramref name="read"/> returns, which is kept in its place.
    /// </summary>
    /// <param name="secretName">The name of the secret; a key read from another secret is never returned.</param>
    /// <param name="read">Reads the key from the secret; <see langword="null"/> when it can't.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    public async Task<string> GetAsync(string secretName, Func<Task<string>> read)
    {
        ArgumentException.ThrowIfNullOrEmpty(secretName);
        ArgumentNullException.ThrowIfNull(read);

        var now = _clock.UtcNow;
        var entry = Volatile.Read(ref _entry);

        if (entry is null || entry.ExpiresUtc <= now || !string.Equals(entry.SecretName, secretName, StringComparison.Ordinal))
        {
            var fresh = new Entry(secretName, new Lazy<Task<string>>(read), now + Lifetime);

            // Of the calls that find the key old at the same time, one reads it and the others wait for that read. A call
            // that lost to a read of another secret, while the settings were being changed, reads its own.
            var current = Interlocked.CompareExchange(ref _entry, fresh, entry);

            entry = current == entry || current is null || current.ExpiresUtc <= now || !string.Equals(current.SecretName, secretName, StringComparison.Ordinal)
                ? fresh
                : current;
        }

        try
        {
            return await entry.Key.Value;
        }
        catch
        {
            // A read that failed is not kept: the next call reads again.
            Interlocked.CompareExchange(ref _entry, null, entry);

            throw;
        }
    }

    private sealed record Entry(string SecretName, Lazy<Task<string>> Key, DateTime ExpiresUtc);
}
