namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Thrown when an address's OAuth sign-in cannot give an access token. The message never holds a token or a secret.
/// </summary>
public sealed class EmailOAuthSignInException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    public EmailOAuthSignInException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    public EmailOAuthSignInException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The cause.</param>
    public EmailOAuthSignInException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the sign-in is off for good until someone signs in again, rather than briefly
    /// failing.
    /// </summary>
    public bool IsDisabled { get; init; }
}
