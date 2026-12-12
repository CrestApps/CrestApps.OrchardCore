using System.Collections.Concurrent;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The access tokens of the tenant's OAuth sign-ins, kept in the memory of the tenant's own container (registered as a
/// shell singleton) until a minute before they expire, and never written anywhere else: a token is a password for the
/// next hour, so it does not go to a shared cache.
/// </summary>
public sealed class EmailOAuthAccessTokenCache
{
    private readonly ConcurrentDictionary<string, (string Token, DateTime ExpiresUtc)> _tokens = new(StringComparer.Ordinal);

    /// <summary>
    /// Reads a token that has not expired.
    /// </summary>
    /// <param name="key">The token's key.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    public string Get(string key, DateTime utcNow)
    {
        if (!_tokens.TryGetValue(key, out var entry))
        {
            return null;
        }

        if (entry.ExpiresUtc > utcNow)
        {
            return entry.Token;
        }

        _tokens.TryRemove(key, out _);

        return null;
    }

    /// <summary>
    /// Keeps a token.
    /// </summary>
    /// <param name="key">The token's key.</param>
    /// <param name="token">The token.</param>
    /// <param name="expiresUtc">When it stops being handed out.</param>
    public void Set(string key, string token, DateTime expiresUtc)
        => _tokens[key] = (token, expiresUtc);

    /// <summary>
    /// Forgets every token whose key starts with a prefix, such as all of one address's.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    public void RemoveByPrefix(string prefix)
    {
        foreach (var key in _tokens.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            _tokens.TryRemove(key, out _);
        }
    }
}
