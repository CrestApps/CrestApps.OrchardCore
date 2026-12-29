namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// Why no access token was given.
/// </summary>
public enum OAuthAccessTokenFailure
{
    /// <summary>
    /// A token was given.
    /// </summary>
    None,

    /// <summary>
    /// The secret holds no refresh token.
    /// </summary>
    NoRefreshToken,

    /// <summary>
    /// Another request kept the refresh token in use for too long.
    /// </summary>
    Busy,

    /// <summary>
    /// The token endpoint could not be reached, or did not answer in time.
    /// </summary>
    Unreachable,

    /// <summary>
    /// The token endpoint answered without a token. The error code says why: <c>invalid_grant</c> means the refresh token
    /// no longer works.
    /// </summary>
    Refused,
}
