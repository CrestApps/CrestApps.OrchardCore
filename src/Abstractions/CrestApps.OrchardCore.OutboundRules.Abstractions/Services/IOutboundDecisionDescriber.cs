using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Says in a sentence why a contact can't be made, for the person who wanted to make it.
/// </summary>
public interface IOutboundDecisionDescriber
{
    /// <summary>
    /// Describes why the decision doesn't allow the contact, with the time from which it is allowed when there is one. The
    /// time is in the time zone of the signed-in user, or the site's.
    /// </summary>
    /// <param name="decision">The decision.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/> for a contact that is allowed.</returns>
    Task<string> DescribeAsync(OutboundDecision decision, CancellationToken cancellationToken = default);

    /// <summary>
    /// Describes a reason code.
    /// </summary>
    /// <param name="reasonCode">An <see cref="OutboundReasonCodes"/> value.</param>
    /// <returns>The sentence, or the code itself when it isn't known.</returns>
    string DescribeReason(string reasonCode);
}
