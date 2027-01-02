using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Is told when the outbound rules refuse a contact or hold it back, for a module that reports it or reacts to it. It
/// can't change the answer. A preview and an answer that was given before are not reported.
/// </summary>
public interface IOutboundRefusalObserver
{
    /// <summary>
    /// Handles the refusal.
    /// </summary>
    /// <param name="request">The contact that isn't made.</param>
    /// <param name="decision">The decision.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task RefusedAsync(OutboundContactRequest request, OutboundDecision decision, CancellationToken cancellationToken = default);
}
