using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// Whether a person has signed what they need: where they stand with each document asked about.
/// </summary>
public sealed class WaiverCompliance
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public PartyRef Party { get; init; }

    /// <summary>
    /// Gets or sets where the person stands with each document, in the order the documents were asked about (by name
    /// when every active document was asked about).
    /// </summary>
    public IReadOnlyList<WaiverStanding> Standings { get; init; } = [];

    /// <summary>
    /// Gets whether the person's signature counts for every document.
    /// </summary>
    public bool IsMet
        => Standings.All(standing => standing.IsSigned);

    /// <summary>
    /// Gets the documents the person still has to sign, or sign again.
    /// </summary>
    public IEnumerable<WaiverStanding> Outstanding
        => Standings.Where(standing => !standing.IsSigned);
}
