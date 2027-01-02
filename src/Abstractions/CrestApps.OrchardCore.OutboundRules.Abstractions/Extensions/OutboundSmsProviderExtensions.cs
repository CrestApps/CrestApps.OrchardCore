using CrestApps.OrchardCore.OutboundRules.Services;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Sends a text that has a permit through the provider the outbound rules guard.
/// </summary>
public static class OutboundSmsProviderExtensions
{
    /// <summary>
    /// Uses the permit of one text and returns the provider that sends it. A provider nobody guards sends nothing.
    /// </summary>
    /// <param name="provider">The provider, as Orchard Core's resolver returned it.</param>
    /// <param name="message">The text.</param>
    /// <param name="permit">The permit.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <exception cref="OutboundPermitException">The permit doesn't fit the text. Nothing may be sent.</exception>
    public static Task<ISmsProvider> OpenAsync(
        this ISmsProvider provider,
        SmsMessage message,
        OutboundPermit permit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(permit);

        return provider is IGuardedSmsProvider guarded
            ? guarded.OpenAsync(message, permit, cancellationToken)
            : throw new OutboundPermitException(OutboundPermitProblem.Unavailable, "The outbound rules don't guard this SMS provider.");
    }
}
