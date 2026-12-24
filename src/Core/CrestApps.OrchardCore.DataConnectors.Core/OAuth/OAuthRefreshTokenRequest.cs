namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// What an access token is asked for with, from a refresh token kept in a text secret.
/// </summary>
public sealed class OAuthRefreshTokenRequest
{
    /// <summary>
    /// Gets the key the access token is cached under. It starts with a prefix of the caller's own and names everything
    /// that makes the token another one, such as the scope.
    /// </summary>
    public string CacheKey { get; init; }

    /// <summary>
    /// Gets the name of the text secret that holds the refresh token.
    /// </summary>
    public string SecretName { get; init; }

    /// <summary>
    /// Gets what the secret is, shown in the list of secrets once the provider gave a new refresh token.
    /// </summary>
    public string SecretDescription { get; init; }

    /// <summary>
    /// Gets the name of the HTTP client the token endpoint is called with.
    /// </summary>
    public string HttpClientName { get; init; }

    /// <summary>
    /// Gets the token endpoint and the app registered there.
    /// </summary>
    public OAuthTokenEndpoint Endpoint { get; init; }

    /// <summary>
    /// Gets the scopes to ask for, or <see langword="null"/> for those of the sign-in.
    /// </summary>
    public string Scope { get; init; }
}
