namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Takes what came of a permit, so only contacts that were made count as attempts. Until something is reported, a used
/// permit counts as an attempt with an unknown end.
/// </summary>
public interface IOutboundAttemptReporter
{
    /// <summary>
    /// Reports what the carrier answered.
    /// </summary>
    /// <param name="permit">The permit the contact was made with.</param>
    /// <param name="state">What the carrier answered.</param>
    /// <param name="providerReference">The carrier's id of the call or message, when it gave one.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task ReportAsync(
        OutboundPermit permit,
        OutboundAttemptState state,
        string providerReference = null,
        CancellationToken cancellationToken = default);
}
