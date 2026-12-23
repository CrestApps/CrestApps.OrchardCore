namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// The ways of renewing agreements that only another feature can carry out. Until one says it does
/// (<c>AddAgreementRenewalByProposal</c>), the editors don't offer them.
/// </summary>
public sealed class AgreementRenewalOptions
{
    /// <summary>
    /// Gets or sets whether a feature makes renewal proposals (<see cref="AgreementRenewalPolicy.ByProposal"/>).
    /// </summary>
    public bool ByProposal { get; set; }
}
