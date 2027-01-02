namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Keeps the consents people gave: who, for what, in which words, until when. A stop is not kept here:
/// <see cref="IConsentService"/> records it, and it always wins over a consent.
/// </summary>
public interface IConsentGrantService
{
    /// <summary>
    /// Records a consent. The same consent recorded twice is one record. Nothing here takes back a stop.
    /// </summary>
    /// <param name="request">The consent.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<ConsentGrantResult> RecordAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns what is missing or wrong in a consent, without recording it.
    /// </summary>
    /// <param name="request">The consent.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ConsentGrantProblem>> ValidateAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a consent, or <see langword="null"/>.
    /// </summary>
    /// <param name="id">The consent's id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<ConsentGrant> GetAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns every consent for an address, whatever its channel or state, the latest first.
    /// </summary>
    /// <param name="address">A phone number in E.164 form, or an e-mail address.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ConsentGrant>> FindAsync(string address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of consents.
    /// </summary>
    /// <param name="query">Which.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<ConsentGrantPage> ListAsync(ConsentGrantQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws a consent, and returns whether it counted until now.
    /// </summary>
    /// <param name="id">The consent's id.</param>
    /// <param name="reason">Why.</param>
    /// <param name="userId">The user who recorded the withdrawal.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<bool> RevokeAsync(string id, string reason, string userId = null, CancellationToken cancellationToken = default);
}
