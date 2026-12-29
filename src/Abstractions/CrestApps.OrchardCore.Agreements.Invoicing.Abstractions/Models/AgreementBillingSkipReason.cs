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

    /// <summary>
    /// The hours past what is included are of a period that ended before the site had the agreement, or before it closed
    /// periods: they count as settled elsewhere.
    /// </summary>
    History,
}
