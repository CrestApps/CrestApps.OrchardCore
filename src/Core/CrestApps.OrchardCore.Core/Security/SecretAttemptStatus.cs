namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Whether a try at a secret may be checked (<see cref="SecretAttemptLimiter.BeginAttemptAsync"/>).
/// </summary>
public enum SecretAttemptStatus
{
    /// <summary>
    /// The secret may be checked; end the try with <see cref="SecretAttemptLimiter.EndAttemptAsync"/>.
    /// </summary>
    Allowed,

    /// <summary>
    /// Too many wrong tries: the person waits for <see cref="SecretAttemptLimiter.Window"/> before trying again.
    /// </summary>
    LockedOut,

    /// <summary>
    /// Too many tries are being checked at this moment, or the count couldn't be read: try again in a moment. Nothing
    /// was counted.
    /// </summary>
    Busy,
}
