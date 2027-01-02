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
    /// A payment cleared for a transaction that owes nothing any more, because it was paid another way, such as in a
    /// second tab of a pay link, or canceled while the payment was settling. The money was taken and pays nothing until
    /// someone refunds it or applies it by hand.
    /// Also a payment, or the part of one, that could not be recorded on what it was made for.
    /// </summary>
    public const string PaymentNotApplied = "PaymentNotApplied";

    /// <summary>
    /// A notice about a payment of an account reached nobody, because the account has no billing contact.
    /// </summary>
    public const string PayerNotTold = "PayerNotTold";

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

    /// <summary>
    /// What was paid for could not be delivered: something an order paid later held back until its payment (a download, a
    /// membership, a gift card), or a site that was given up. The payment stands: give the buyer what is missing by hand, or
    /// refund it.
    /// </summary>
    public const string OrderNotDelivered = "OrderNotDelivered";

    /// <summary>
    /// An order stored before orders kept their currency has none, and nothing on record tells which one it is in, so it can't
    /// be paid: edit it, check its prices and save it. It's resolved once the order has a currency.
    /// </summary>
    public const string OrderWithoutCurrency = "OrderWithoutCurrency";

    /// <summary>
    /// An order was charged in another currency than its products were priced in, at the same number: compare the two amounts
    /// and settle the difference with the buyer.
    /// </summary>
    public const string OrderChargedInAnotherCurrency = "OrderChargedInAnotherCurrency";
}
