using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The credentials of a remote connection that signs in with <see cref="IConnectionAuthMetadata"/>, such as an MCP or A2A
/// connection, and the server each of them is sent to: the connection's own, or the OAuth 2.0 token endpoint. The editors and
/// the imports use the same rule.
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
        if (CredentialDestination.IsAnotherServer(storedEndpoint, endpoint))
        {
            return _names;
        }

        return CredentialDestination.IsAnotherServer(storedTokenEndpoint, tokenEndpoint) ? _tokenEndpointNames : [];
    }

    /// <summary>
    /// Gets the names of the credentials that must not be kept, as <see cref="GetMoved(string, string, string, string)"/> does,
    /// when the way to sign in can change too. A connection that didn't sign in with OAuth 2.0 has no token endpoint in use, so
    /// a credential of OAuth 2.0 that is left behind counts as one of another server.
    /// </summary>
    /// <param name="storedType">The stored way to sign in.</param>
    /// <param name="storedEndpoint">The stored endpoint.</param>
    /// <param name="endpoint">The next endpoint.</param>
    /// <param name="storedTokenEndpoint">The stored OAuth 2.0 token endpoint.</param>
    /// <param name="tokenEndpoint">The next OAuth 2.0 token endpoint.</param>
    /// <returns>The names of the credentials that must not be kept.</returns>
    public static IReadOnlyList<string> GetMoved(ClientAuthenticationType storedType, string storedEndpoint, string endpoint, string storedTokenEndpoint, string tokenEndpoint)
    {
        var moved = GetMoved(storedEndpoint, endpoint, storedTokenEndpoint, tokenEndpoint);

        return moved.Count == 0 && !UsesTokenEndpoint(storedType) ? _tokenEndpointNames : moved;
    }

    /// <summary>
    /// Whether a way to sign in sends its credential to a token endpoint.
    /// </summary>
    /// <param name="authenticationType">The way to sign in.</param>
    /// <returns><see langword="true"/> for the OAuth 2.0 types.</returns>
    public static bool UsesTokenEndpoint(ClientAuthenticationType authenticationType)
        => authenticationType
            is ClientAuthenticationType.OAuth2ClientCredentials
            or ClientAuthenticationType.OAuth2PrivateKeyJwt
            or ClientAuthenticationType.OAuth2Mtls;

    /// <summary>
    /// Whether a change would send a stored credential of the connection to another server: another address, another token
    /// endpoint, or the first token endpoint after another way to sign in.
    /// </summary>
    /// <param name="currentType">The stored way to sign in.</param>
    /// <param name="currentAddress">The stored address.</param>
    /// <param name="currentTokenEndpoint">The stored token endpoint.</param>
    /// <param name="newType">The new way to sign in.</param>
    /// <param name="newAddress">The new address.</param>
    /// <param name="newTokenEndpoint">The new token endpoint.</param>
    /// <returns><see langword="true"/> when the stored credentials may not be kept.</returns>
    public static bool HasMoved(
        ClientAuthenticationType currentType,
        string currentAddress,
        string currentTokenEndpoint,
        ClientAuthenticationType newType,
        string newAddress,
        string newTokenEndpoint)
        => CredentialDestination.IsAnotherServer(currentAddress, newAddress) ||
            (UsesTokenEndpoint(newType) &&
            (!UsesTokenEndpoint(currentType) || CredentialDestination.IsAnotherServer(currentTokenEndpoint, newTokenEndpoint)));

    /// <summary>
    /// Gets the names of the credentials a way to sign in uses. The name of a secret kept for any other one would come back
    /// with a later change of the type, when nobody knows any more which server it was chosen for.
    /// </summary>
    /// <param name="authenticationType">The way to sign in.</param>
    /// <returns>The names, the required one first.</returns>
    public static IReadOnlyList<string> GetUsed(ClientAuthenticationType authenticationType)
        => authenticationType switch
        {
            ClientAuthenticationType.ApiKey => [nameof(IConnectionAuthMetadata.ApiKey)],
            ClientAuthenticationType.Basic => [nameof(IConnectionAuthMetadata.BasicPassword)],
            ClientAuthenticationType.OAuth2ClientCredentials => [nameof(IConnectionAuthMetadata.OAuth2ClientSecret)],
            ClientAuthenticationType.OAuth2PrivateKeyJwt => [nameof(IConnectionAuthMetadata.OAuth2PrivateKey)],
            ClientAuthenticationType.OAuth2Mtls => [nameof(IConnectionAuthMetadata.OAuth2ClientCertificate), nameof(IConnectionAuthMetadata.OAuth2ClientCertificatePassword)],
            _ => [],
        };
}
