namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// The kinds of <see cref="PaymentIssue"/> the commerce modules record. The kind is an open string, so another module
/// may record its own.
/// </summary>
public static class PaymentIssueKinds
{
    /// <summary>
    /// A payment had to be refunded, such as for a checkout that could not complete, and the refund could not be issued.
    /// </summary>
    public const string RefundFailed = "RefundFailed";

    /// <summary>
    /// A subscription was canceled, paused or resumed here, and the payment provider refused to do the same, so the
    /// customer may still be billed.
    /// </summary>
    public const string GatewaySubscriptionChangeFailed = "GatewaySubscriptionChangeFailed";

    /// <summary>
    /// A payment was settled and a discount provider could not record the redemption of its code.
    /// </summary>
    public const string DiscountRedemptionFailed = "DiscountRedemptionFailed";

    /// <summary>
    /// A customer credit change a ledger entry stands for could not be made, such as credit kept for a payer who can no
    /// longer hold it, or credit to take back that was spent already: the entry and the credit disagree until someone
    /// corrects one of them.
    /// </summary>
    public const string CreditNotReconciled = "CreditNotReconciled";

    /// <summary>
    /// A transaction was charged to its owner's saved payment method on its schedule and every retry was declined (or the
    /// card needed its holder's approval), so the owner was asked to pay it themselves.
    /// </summary>
    public const string AutoChargeFailed = "AutoChargeFailed";

    /// <summary>
    /// A payment that had cleared was returned by the payer's bank, such as a bank debit returned for insufficient funds,
    /// so what it paid is owed again; or a payment recorded here was taken back where it came from.
    /// </summary>
    public const string PaymentReturned = "PaymentReturned";

    /// <summary>
    /// The payment provider never said whether it took a payment. Nothing else is charged for the debt until someone
    /// looks the payment up at the provider.
    /// </summary>
    public const string PaymentUnresolved = "PaymentUnresolved";

    /// <summary>
    /// A payment cleared for a transaction that owes nothing any more, because it was paid another way or canceled while
    /// the payment was settling. The money was taken and pays nothing until someone refunds it.
    /// Also a payment, or the part of one, that could not be recorded on what it was made for.
    /// </summary>
    public const string PaymentNotApplied = "PaymentNotApplied";

    /// <summary>
    /// A notice about a payment of an account reached nobody, because the account has no billing contact.
    /// </summary>
    public const string PayerNotTold = "PayerNotTold";
}
