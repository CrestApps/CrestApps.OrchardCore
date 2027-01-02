namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Reads facts a rule needs. A source is scoped and registered with <c>AddOutboundFactSource&lt;T&gt;()</c>; it is
/// asked once for a decision and again immediately before the carrier. When several sources give the same fact, the one
/// registered last does.
/// </summary>
public interface IOutboundFactSource
{
    /// <summary>
    /// Gets the keys of the facts the source gives.
    /// </summary>
    IReadOnlyCollection<string> Keys { get; }

    /// <summary>
    /// Reads the facts. A source that can't read one returns it as <see cref="OutboundFact.Unavailable"/>; an exception
    /// makes every fact of the source unavailable.
    /// </summary>
    /// <param name="context">The contact that is decided about.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default);
}
