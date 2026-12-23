namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// What a charge of an agreement is for.
/// </summary>
public enum AgreementBillingChargeKind
{
    /// <summary>
    /// A period of a recurring line.
    /// </summary>
    RecurringLine,

    /// <summary>
    /// The hours past what a closed period covered.
    /// </summary>
    Overage,

    /// <summary>
    /// A milestone.
    /// </summary>
    Milestone,

    /// <summary>
    /// A top-up of an entitlement.
    /// </summary>
    TopUp,
}
