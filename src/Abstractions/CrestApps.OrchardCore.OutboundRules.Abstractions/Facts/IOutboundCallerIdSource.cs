using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// A list of the numbers the site may show or send from, such as the numbers it has with a carrier. Register one with
/// <c>AddOutboundCallerIdSource&lt;T&gt;()</c>.
/// </summary>
public interface IOutboundCallerIdSource
{
    /// <summary>
    /// Returns what the list says about a number, or <see langword="null"/> when the site keeps no list here. An
    /// exception makes the answer unavailable.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<CallerIdAnswer> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default);
}
