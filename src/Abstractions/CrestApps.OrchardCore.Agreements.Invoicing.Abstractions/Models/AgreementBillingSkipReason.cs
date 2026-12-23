namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// Why something an agreement comes to isn't billed.
/// </summary>
public enum AgreementBillingSkipReason
{
    /// <summary>
    /// It was due before the first day billed.
    /// </summary>
    BeforeBillFrom,

    /// <summary>
    /// The hours past what is included have no overage rate.
    /// </summary>
    NoOverageRate,
}
