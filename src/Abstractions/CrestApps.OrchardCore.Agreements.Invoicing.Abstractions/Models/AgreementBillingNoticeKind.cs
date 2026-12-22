namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// What the observers of agreement billing are told.
/// </summary>
public enum AgreementBillingNoticeKind
{
    /// <summary>
    /// The agreement is to be charged automatically, but its account has no default payment method.
    /// </summary>
    PaymentSetupMissing,

    /// <summary>
    /// The account has a default payment method that can be charged again.
    /// </summary>
    PaymentSetupCompleted,

    /// <summary>
    /// An invoice of the agreement became overdue, and none was before.
    /// </summary>
    Overdue,

    /// <summary>
    /// No invoice of the agreement is overdue any more.
    /// </summary>
    PaymentsCurrent,
}
