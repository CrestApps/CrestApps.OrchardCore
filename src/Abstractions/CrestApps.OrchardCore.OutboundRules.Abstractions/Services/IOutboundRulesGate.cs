using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// The one question every call and text asks: may this contact be made now? Ask <see cref="DecideAsync"/> when work is
/// chosen and <see cref="ConfirmAsync"/> immediately before the carrier. Both refuse when anything goes wrong, and
/// neither throws for it.
/// </summary>
public interface IOutboundRulesGate
{
    /// <summary>
    /// Decides whether a contact may be made, and stores the decision with its evidence. The same attempt key always
    /// has one stored decision, which a repeated question brings up to date.
    /// </summary>
    /// <param name="request">The contact.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundDecision> DecideAsync(OutboundContactRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Decides again with what is known now, and gives the permit the carrier adapter needs when the contact is
    /// allowed. Ask it immediately before the carrier.
    /// </summary>
    /// <param name="attemptKey">The attempt's key, as given to <see cref="DecideAsync"/>.</param>
    /// <param name="options">What differs from the first question, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundConfirmation> ConfirmAsync(
        string attemptKey,
        OutboundConfirmOptions options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Decides and confirms in one step, for a path that chooses and makes the contact at the same moment.
    /// </summary>
    /// <param name="request">The contact.</param>
    /// <param name="options">How it is confirmed, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundConfirmation> AuthorizeAsync(
        OutboundContactRequest request,
        OutboundConfirmOptions options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns what would be decided, and stores nothing.
    /// </summary>
    /// <param name="request">The contact. It needs no attempt key.</param>
    /// <param name="options">The time to judge it for, or <see langword="null"/> for now.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundDecision> PreviewAsync(
        OutboundContactRequest request,
        OutboundPreviewOptions options = null,
        CancellationToken cancellationToken = default);
}
