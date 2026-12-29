namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// An access token, or why there is none.
/// </summary>
public sealed class OAuthAccessTokenResult
{
    /// <summary>
    /// Gets the access token, or <see langword="null"/>.
    /// </summary>
    public string AccessToken { get; init; }

    /// <summary>
    /// Gets why there is no token.
    /// </summary>
    public OAuthAccessTokenFailure Failure { get; init; }

    /// <summary>
    /// Gets the error code of the token endpoint, when it was asked.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether asking again later may work.
    /// </summary>
    public bool IsTransient { get; init; }
}
