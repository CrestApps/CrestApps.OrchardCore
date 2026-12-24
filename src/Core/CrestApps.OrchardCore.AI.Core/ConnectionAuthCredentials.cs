using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The credentials of a remote connection that signs in with <see cref="IConnectionAuthMetadata"/>, such as an MCP or A2A
/// connection, and the server each of them is sent to.
/// </summary>
public static class ConnectionAuthCredentials
{
    private static readonly string[] _tokenEndpointNames =
    [
        nameof(IConnectionAuthMetadata.OAuth2ClientSecret),
        nameof(IConnectionAuthMetadata.OAuth2PrivateKey),
        nameof(IConnectionAuthMetadata.OAuth2ClientCertificate),
        nameof(IConnectionAuthMetadata.OAuth2ClientCertificatePassword),
    ];

    private static readonly string[] _names =
    [
        nameof(IConnectionAuthMetadata.ApiKey),
        nameof(IConnectionAuthMetadata.BasicPassword),
        .. _tokenEndpointNames,
    ];

    /// <summary>
    /// Gets the names of every credential.
    /// </summary>
    public static IReadOnlyList<string> Names => _names;

    /// <summary>
    /// Gets the names of the credentials that were entered for another server than the next one. The endpoint gets every
    /// credential, or the access token a credential was exchanged for. The token endpoint gets those of OAuth 2.0.
    /// </summary>
    /// <param name="storedEndpoint">The stored endpoint.</param>
    /// <param name="endpoint">The next endpoint.</param>
    /// <param name="storedTokenEndpoint">The stored OAuth 2.0 token endpoint.</param>
    /// <param name="tokenEndpoint">The next OAuth 2.0 token endpoint.</param>
    /// <returns>The names of the credentials that must not be kept.</returns>
    public static IReadOnlyList<string> GetMoved(string storedEndpoint, string endpoint, string storedTokenEndpoint, string tokenEndpoint)
    {
        if (RemoteServerAddress.IsMove(storedEndpoint, endpoint))
        {
            return _names;
        }

        return RemoteServerAddress.IsMove(storedTokenEndpoint, tokenEndpoint) ? _tokenEndpointNames : [];
    }
}
