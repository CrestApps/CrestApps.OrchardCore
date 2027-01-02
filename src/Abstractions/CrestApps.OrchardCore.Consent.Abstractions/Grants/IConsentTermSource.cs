namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Says how long an implied consent lasts. Outbound Rules does from the law of the person's place.
/// </summary>
public interface IConsentTermSource
{
    /// <summary>
    /// Returns when an implied consent ends, or <see langword="null"/> when the source can't say.
    /// </summary>
    /// <param name="request">The consent, with its channel, address, basis and the time it was given.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<DateTime?> GetEndAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default);
}
