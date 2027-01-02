namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Thrown when a provider's mail API answers with an error. It holds the status and the provider's error code only.
/// </summary>
public sealed class EmailPushSourceException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    public EmailPushSourceException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    public EmailPushSourceException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The cause.</param>
    public EmailPushSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The provider's error code.</param>
    public EmailPushSourceException(int status, string code)
        : base(string.IsNullOrEmpty(code) ? $"The provider answered {status}." : $"The provider answered {status} ({code}).")
    {
        Status = status;
        Code = code;
    }

    /// <summary>
    /// Gets the HTTP status.
    /// </summary>
    public int Status { get; }

    /// <summary>
    /// Gets the provider's error code.
    /// </summary>
    public string Code { get; }
}
