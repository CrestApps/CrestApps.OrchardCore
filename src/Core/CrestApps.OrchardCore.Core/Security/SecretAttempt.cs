namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// A try at a secret, begun with <see cref="SecretAttemptLimiter.BeginAttemptAsync"/>.
/// </summary>
/// <param name="Status">Whether the secret may be checked.</param>
/// <param name="Id">The try while it is being checked, or <see langword="null"/> when it wasn't allowed.</param>
public readonly record struct SecretAttempt(SecretAttemptStatus Status, string Id)
{
    /// <summary>
    /// Gets whether the secret may be checked.
    /// </summary>
    public bool IsAllowed => Status == SecretAttemptStatus.Allowed;
}
