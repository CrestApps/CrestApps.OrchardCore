namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// What an authorization covers.
/// </summary>
public enum PaymentAuthorizationSourceScope
{
    /// <summary>
    /// Charges for one record, such as one agreement. Without a record it covers nothing.
    /// </summary>
    Record = 0,

    /// <summary>
    /// Charges for any record of one kind, such as any invoice of the payer.
    /// </summary>
    Kind = 1,

    /// <summary>
    /// Any charge the payer owes.
    /// </summary>
    Any = 2,
}
