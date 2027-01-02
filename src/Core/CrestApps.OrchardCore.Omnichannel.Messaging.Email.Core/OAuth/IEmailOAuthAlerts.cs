namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Tells the people who manage an address that its OAuth sign-in stopped working.
/// </summary>
public interface IEmailOAuthAlerts
{
    /// <summary>
    /// The sign-in of an address stopped working and its sources are off.
    /// </summary>
    /// <param name="addressId">The address's identifier.</param>
    /// <param name="reason">What the provider said, without any token.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SignInDisabledAsync(string addressId, string reason, CancellationToken cancellationToken = default);
}
