namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

/// <summary>
/// Thrown when an address that signs in with OAuth names a mail server that isn't its provider's, so the access token was
/// not sent. Its message is safe to show to whoever set up the server.
/// </summary>
public sealed class EmailOAuthHostNotAllowedException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthHostNotAllowedException"/> class.
    /// </summary>
    /// <param name="host">The mail server's host.</param>
    /// <param name="provider">The provider the address signed in with.</param>
    public EmailOAuthHostNotAllowedException(string host, string provider)
        : base($"'{host}' is not a mail server of {provider}, so it was not contacted and the sign-in was not sent.")
    {
        Host = host;
        Provider = provider;
    }

    /// <summary>
    /// Gets the mail server's host.
    /// </summary>
    public string Host { get; }

    /// <summary>
    /// Gets the provider the address signed in with.
    /// </summary>
    public string Provider { get; }
}
