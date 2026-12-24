using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Services;

/// <summary>
/// Answers "has this person signed what they need?", so another module can gate a registration or a check-in on it.
/// A signature counts until it is withdrawn, the re-sign interval passes, or a newer version asks everyone to sign
/// again. A retired document is never needed.
/// </summary>
/// <remarks>
/// A module that gates on waivers calls <see cref="CheckAsync"/> with the person and the documents it needs, and when
/// <see cref="WaiverCompliance.IsMet"/> is <see langword="false"/>, sends the person (or their guardian) to
/// <see cref="WaiverLinks.Sign"/> with a return address.
/// </remarks>
public interface IWaiverComplianceService
{
    /// <summary>
    /// Gets where a person stands with documents.
    /// </summary>
    /// <param name="party">The person: a user party, a dependent, or a party of another kind, such as a contact.</param>
    /// <param name="documentIds">The documents needed; <see langword="null"/> or empty for every active document. Ids
    /// that name no document, or a retired one, are left out.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Where the person stands with each document.</returns>
    Task<WaiverCompliance> CheckAsync(PartyRef party, IEnumerable<string> documentIds = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person's signature counts for every document needed.
    /// </summary>
    /// <param name="party">The person.</param>
    /// <param name="documentIds">The documents needed; <see langword="null"/> or empty for every active document.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the person signed everything needed.</returns>
    Task<bool> HasSignedAsync(PartyRef party, IEnumerable<string> documentIds = null, CancellationToken cancellationToken = default);
}
