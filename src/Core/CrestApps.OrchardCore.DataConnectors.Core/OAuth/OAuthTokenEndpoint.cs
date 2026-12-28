using CrestApps.OrchardCore.DataConnectors.Http;

namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// The token endpoint of an OAuth 2.0 provider and the app registered there.
/// </summary>
public sealed class OAuthTokenEndpoint
{
    /// <summary>
    /// Gets the address of the token endpoint. It must use HTTPS.
    /// </summary>
    public string Url { get; init; }

    /// <summary>
    /// Gets the client id of the app.
    /// </summary>
    public string ClientId { get; init; }

    /// <summary>
    /// Gets the client secret of the app, or <see langword="null"/> for an app without one.
    /// </summary>
    public string ClientSecret { get; init; }

    /// <summary>
    /// Gets how the app proves who it is.
    /// </summary>
    public OAuthClientAuthentication ClientAuthentication { get; init; }
}
