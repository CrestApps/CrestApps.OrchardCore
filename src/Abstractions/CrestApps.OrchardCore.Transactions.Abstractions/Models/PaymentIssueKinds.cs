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
    /// A payment settled for less than the checkout costs by the time it completed, such as when the buyer changed
    /// shipping after the payment was begun. The checkout was not completed and the payment was refunded.
    /// </summary>
    public const string PaymentShortOfInvoice = "PaymentShortOfInvoice";

    /// <summary>
    /// One network or one customer had card payments declined until the card-testing protection stopped them. Someone
    /// may be testing stolen cards on the store.
    /// </summary>
    public const string SuspectedCardTesting = "SuspectedCardTesting";

    /// <summary>
    /// Card payments were declined across the store far more often than usual, and the store's decline-spike action
    /// applies for a while.
    /// </summary>
    public const string DeclineSpike = "DeclineSpike";

    /// <summary>
    /// A payment was collected for transactions that no longer owed it, such as a second tab of a pay link paid after
    /// the first, so it was not applied to any of them and needs to be refunded or applied by hand.
    /// </summary>
    public const string PaymentNotApplied = "PaymentNotApplied";

    /// <summary>
    /// A payment begun for a checkout never got a final answer from its provider (the provider was turned off, or kept
    /// refusing to cancel it) within the longest time a checkout waits, so the checkout was expired and what it held let
    /// go. Check at the gateway whether the payment was taken, and refund it if so.
    /// </summary>
    public const string PaymentNotConfirmed = "PaymentNotConfirmed";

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
    /// An order was paid after its stock hold ran out, and the units it bought had been sold to someone else meanwhile.
    /// The paid order was sold anyway (refusing it would mean a refund), so the stock count is below zero: get more units
    /// in, or cancel and refund the order.
    /// </summary>
    public const string SoldWithoutStock = "SoldWithoutStock";

    /// <summary>
    /// An installment plan was paid in full, and telling what it paid for (such as releasing an order paid later, with
    /// its downloads and memberships) kept failing, so it is no longer tried: release it by hand.
    /// </summary>
    public const string CompletionNotAnnounced = "CompletionNotAnnounced";
}
