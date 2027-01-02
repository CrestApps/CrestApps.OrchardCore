using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Says how a number that sends texts is registered with the carriers. Register one with
/// <c>AddSenderRegistrationProvider&lt;T&gt;()</c>.
/// </summary>
public interface ISenderRegistrationProvider
{
    /// <summary>
    /// Gets the order the provider is asked in. The first that knows the number answers, so what a carrier says comes
    /// before what a person entered.
    /// </summary>
    int Order => 0;

    /// <summary>
    /// Returns the registration of a number, or <see langword="null"/> when this provider doesn't know the number. An
    /// exception makes the answer unavailable.
    /// </summary>
    /// <param name="number">The number that sends; the default value for the carrier's default.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<SenderRegistrationFact> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default);
}
