using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Reads an app registration from a Data Connection: an HTTP API connection with OAuth 2.0 authentication, whose client id
/// is in its settings and whose client secret is one of its protected secrets. The app registration is kept once and
/// shared by every address that signs in with it, as any other system the site connects to.
/// </summary>
public sealed class DataConnectionEmailOAuthAppCredentialsSource : IEmailOAuthAppCredentialsSource
{
    private readonly IDataConnectionResolver _connections;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataConnectionEmailOAuthAppCredentialsSource"/> class.
    /// </summary>
    /// <param name="connections">The Data Connections.</param>
    public DataConnectionEmailOAuthAppCredentialsSource(IDataConnectionResolver connections)
    {
        _connections = connections;
    }

    /// <inheritdoc/>
    public async Task<EmailOAuthAppCredentials> GetAsync(string connectionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(connectionId) || await _connections.ResolveAsync(connectionId, cancellationToken) is not { } context)
        {
            return null;
        }

        var clientId = context.Connection.GetOrCreate<HttpConnectionSettings>().Authentication?.ClientId?.Trim();

        return string.IsNullOrEmpty(clientId)
            ? null
            : new EmailOAuthAppCredentials(clientId, context.Secrets.Get(HttpAuthenticationSecrets.ClientSecret));
    }
}

/// <summary>
/// Keeps refresh tokens as text secrets of Orchard Core Secrets, so they are encrypted at rest (or kept in a vault, when
/// the site uses one) and never stored with the address.
/// </summary>
public sealed class SecretsEmailOAuthRefreshTokenStore : IEmailOAuthRefreshTokenStore
{
    private readonly ISecretManager _secretManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretsEmailOAuthRefreshTokenStore"/> class.
    /// </summary>
    /// <param name="secretManager">Orchard Core Secrets.</param>
    public SecretsEmailOAuthRefreshTokenStore(ISecretManager secretManager)
    {
        _secretManager = secretManager;
    }

    /// <inheritdoc/>
    public async Task<string> GetAsync(string secretName)
    {
        if (string.IsNullOrWhiteSpace(secretName))
        {
            return null;
        }

        var secret = await _secretManager.GetSecretAsync<TextSecret>(secretName);

        return string.IsNullOrEmpty(secret?.Text) ? null : secret.Text;
    }

    /// <inheritdoc/>
    public Task SaveAsync(string secretName, string refreshToken, string description)
    {
        ArgumentException.ThrowIfNullOrEmpty(secretName);
        ArgumentException.ThrowIfNullOrEmpty(refreshToken);

        return _secretManager.SaveSecretAsync(secretName, new TextSecret { Text = refreshToken }, new SecretSaveOptions { Description = description });
    }
}
