namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Stops the setup of a sold site for a known reason, whose message staff read on the job.
/// </summary>
internal sealed class SiteSetupException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteSetupException"/> class.
    /// </summary>
    /// <param name="message">What stopped the setup, and what staff can do about it.</param>
    /// <param name="innerException">The error behind it, for the log.</param>
    public SiteSetupException(string message, Exception innerException = null)
        : base(message, innerException)
    {
    }
}
