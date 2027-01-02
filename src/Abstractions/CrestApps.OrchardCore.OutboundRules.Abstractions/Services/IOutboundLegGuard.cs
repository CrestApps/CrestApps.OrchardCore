using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Checks a leg at the last moment before a carrier adapter calls its carrier, and marks its permit as used. Every
/// adapter calls it immediately before the request.
/// </summary>
public interface IOutboundLegGuard
{
    /// <summary>
    /// Uses a leg. An internal leg passes; a leg to a number needs a permit that is for this channel, number and caller
    /// id, hasn't ended, and wasn't used for the same part of the attempt.
    /// </summary>
    /// <param name="leg">The leg.</param>
    /// <param name="channel">The channel the adapter uses.</param>
    /// <param name="callerId">The number the adapter shows; the default value for the carrier's default.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <exception cref="OutboundPermitException">The leg may not be used. Nothing may be sent to the carrier.</exception>
    Task UseAsync(
        OutboundLeg leg,
        string channel,
        PhoneNumber callerId,
        CancellationToken cancellationToken = default);
}
