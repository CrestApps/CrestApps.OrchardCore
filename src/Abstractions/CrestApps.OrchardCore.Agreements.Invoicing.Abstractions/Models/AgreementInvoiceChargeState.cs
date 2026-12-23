namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// Where the automatic charge of an invoice of an agreement stands.
/// </summary>
public enum AgreementInvoiceChargeState
{
    /// <summary>
    /// It isn't issued, isn't charged automatically, or wasn't looked at yet.
    /// </summary>
    None,

    /// <summary>
    /// It is scheduled.
    /// </summary>
    Scheduled,

    /// <summary>
    /// There was no payment method to charge, or it was declined for good. It is charged once a payment method is added.
    /// </summary>
    Awaiting,

    /// <summary>
    /// It was taken off because the agreement is collected by hand, and is put back if it no longer is.
    /// </summary>
    Stopped,

    /// <summary>
    /// It was taken off because days on the invoice are to be credited, and is put back once they are.
    /// </summary>
    Held,

    /// <summary>
    /// Someone took it off, so it stays off.
    /// </summary>
    Left,
}
