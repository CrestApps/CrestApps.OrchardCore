using System.Collections.Concurrent;

namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// The access tokens a tenant got from refresh tokens, kept in the memory of the tenant's own container (a shell
/// singleton) until shortly before they expire, and never written anywhere else: a token is a password for the next hour,
/// so it does not go to a shared cache. Every user of the cache starts its keys with a prefix of its own.
/// </summary>
public sealed class OAuthAccessTokenCache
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
    /// Forgets a token, such as one the API refused.
    /// </summary>
    /// <param name="key">The token's key.</param>
    public void Remove(string key)
        => _tokens.TryRemove(key, out _);

    /// <summary>
    /// Forgets every token whose key starts with a prefix, such as all of one sign-in's.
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
