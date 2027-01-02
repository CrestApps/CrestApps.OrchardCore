using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// An SMS provider the outbound rules stand in front of. Every provider Orchard Core's resolver returns is one while the
/// Outbound Rules feature is on, so a text leaves in one of two ways: with a permit, through
/// <see cref="OpenAsync"/>, or through <see cref="ISmsProvider"/>'s own method, which asks the rules itself.
/// </summary>
public interface IGuardedSmsProvider : ISmsProvider
{
    /// <summary>
    /// Uses the permit of one text and returns the provider that sends it, with whatever else that provider can do, such
    /// as reporting its message id. The rules aren't asked again.
    /// </summary>
    /// <param name="message">The text.</param>
    /// <param name="permit">The permit, which has to be for the text's number and sender.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <exception cref="OutboundPermitException">The permit doesn't fit the text. Nothing may be sent.</exception>
    Task<ISmsProvider> OpenAsync(
        SmsMessage message,
        OutboundPermit permit,
        CancellationToken cancellationToken = default);
}
