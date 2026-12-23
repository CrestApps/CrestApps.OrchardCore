using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Tells where the credentials of a remote connection, such as an MCP or A2A connection, are sent: to the server itself, or
/// to the OAuth 2.0 token endpoint. The editors and the imports use the same rule.
/// </summary>
public static class ConnectionAuthServers
{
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
    public static IReadOnlyList<string> GetCredentials(ClientAuthenticationType authenticationType)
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
