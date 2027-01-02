namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Says where a person can be, such as by the address on their record. Every source is asked and every place counts;
/// register one with <c>AddLocationEvidenceSource&lt;T&gt;()</c>.
/// </summary>
public interface ILocationEvidenceSource
{
    /// <summary>
    /// Returns the places the source knows, or none. An exception makes the location unavailable.
    /// </summary>
    /// <param name="context">The contact that is decided about.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyCollection<PlaceEvidence>> GetPlacesAsync(OutboundFactContext context, CancellationToken cancellationToken = default);
}
