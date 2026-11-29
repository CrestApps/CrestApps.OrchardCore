namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

/// <summary>
/// Thrown when a mail server's settings name a user but no password is stored, so the server was not contacted.
/// </summary>
public sealed class EmailPasswordNotStoredException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPasswordNotStoredException"/> class.
    /// </summary>
    /// <param name="host">The mail server's host.</param>
    public EmailPasswordNotStoredException(string host)
        : base($"No password is stored for the mail server at '{host}', so it was not contacted. Type the password on the address.")
    {
        Host = host;
    }

    /// <summary>
    /// Gets the mail server's host.
    /// </summary>
    public string Host { get; }
}
