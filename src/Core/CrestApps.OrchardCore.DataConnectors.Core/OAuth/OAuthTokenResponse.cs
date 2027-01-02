namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// The answer of an OAuth 2.0 token endpoint: the tokens, or the code of what went wrong.
/// </summary>
public sealed class OAuthTokenResponse
{
    /// <summary>
    /// Gets the access token, or <see langword="null"/> when none was given.
    /// </summary>
    public string AccessToken { get; init; }

    /// <summary>
    /// Gets the refresh token, when the provider gave a new one.
    /// </summary>
    public string RefreshToken { get; init; }

    /// <summary>
    /// Gets the ID token, when the scopes asked for one.
    /// </summary>
    public string IdToken { get; init; }

    /// <summary>
    /// Gets how many seconds the access token lasts.
    /// </summary>
    public int ExpiresIn { get; init; }

    /// <summary>
    /// Gets what went wrong: the provider's error code, such as <c>invalid_grant</c>, the HTTP status when it gave none,
    /// or one of <see cref="OAuthTokenErrors"/>. Never the provider's description, which can quote what was sent.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether asking again later may work: the provider was down, slow or busy.
    /// </summary>
    public bool IsTransient { get; init; }
}
