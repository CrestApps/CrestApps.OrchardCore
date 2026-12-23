namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// The terms of an agreement that only a billing feature can carry out. Until one says it does
/// (<c>AddAgreementBilling</c>), the editors hide these terms and an agreement that gains one is refused, so no agreement
/// promises, or gives for free, what nothing bills.
/// </summary>
public sealed class AgreementBillingOptions
{
    /// <summary>
    /// Gets or sets whether a feature charges top-ups that have a price.
    /// </summary>
    public bool PricedTopUps { get; set; }

    /// <summary>
    /// Gets or sets whether a feature draws money entitlements (retainers) by what it bills.
    /// </summary>
    public bool MoneyEntitlements { get; set; }

    /// <summary>
    /// Gets or sets whether a feature bills milestones.
    /// </summary>
    public bool Milestones { get; set; }
}
