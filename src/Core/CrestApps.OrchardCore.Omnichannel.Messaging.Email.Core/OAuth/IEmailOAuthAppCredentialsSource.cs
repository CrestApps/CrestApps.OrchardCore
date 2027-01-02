namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Reads the app registration an address signs in with.
/// </summary>
public interface IEmailOAuthAppCredentialsSource
{
    /// <summary>
    /// Reads the client id and secret of an app registration.
    /// </summary>
    /// <param name="connectionId">The identifier of the Data Connection that holds them.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The credentials, or <see langword="null"/> when the connection is missing or has no client id.</returns>
    Task<EmailOAuthAppCredentials> GetAsync(string connectionId, CancellationToken cancellationToken = default);
}
