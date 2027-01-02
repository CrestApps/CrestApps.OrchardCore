using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// Works out what the store kept of an order it canceled, which still counts against the budget of the order's account.
/// </summary>
/// <remarks>
/// It reads the payments ledger itself. The order's own page asks <c>IOrderOperationsService</c>, which cancels checkouts, and
/// the handlers of a checkout can't depend on that.
/// </remarks>
public sealed class KeptOrderMoneyService
{
    // As many of an order's transactions as its own page reads.
    private const int MaxOrderTransactions = 50;

    // What a gateway calls a dispute the store lost, so the money went back to the payer.
    private const string LostDisputeStatus = "lost";

    private readonly ITransactionStore _transactions;
    private readonly IPaymentAttemptStore _attempts;
    private readonly ICheckoutTenderLedger _tenders;
    private readonly IEnumerable<ICheckoutTenderProvider> _tenderProviders;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeptOrderMoneyService"/> class.
    /// </summary>
    /// <param name="transactions">The ledger, with what was owed and paid for the order.</param>
    /// <param name="attempts">The payment attempts, with what a payment the bank returned was for.</param>
    /// <param name="tenders">The balances that paid the order, with what a refund put back on each.</param>
    /// <param name="tenderProviders">The kinds of balances, which say what is owed later, such as the account's terms.</param>
    public KeptOrderMoneyService(
        ITransactionStore transactions,
        IPaymentAttemptStore attempts,
        ICheckoutTenderLedger tenders,
        IEnumerable<ICheckoutTenderProvider> tenderProviders)
    {
        _transactions = transactions;
        _attempts = attempts;
        _tenders = tenders;
        _tenderProviders = tenderProviders;
    }

    /// <summary>
    /// Returns what the store kept of an order, in the order's currency: its total less what it gave back, what the payer's
    /// bank took back in a dispute, and what never came in. That is what was still owed or waived when the order was canceled,
    /// of what was promised (the account's terms, a payment later) or returned by the payer's bank.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<decimal> GetAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var disputed = (order.Disputes ?? [])
            .Where(dispute => dispute.IsClosed &&
                string.Equals(dispute.Status, LostDisputeStatus, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(dispute.Currency ?? order.Currency, order.Currency, StringComparison.OrdinalIgnoreCase))
            .Sum(dispute => dispute.Amount);
        var kept = (order.Total ?? order.Subtotal) - order.RefundedAmount - disputed;
        var tenders = order.Tenders ?? [];
        var owedLater = tenders.Where(IsOwedLater).Sum(tender => tender.Amount);
        var promised = order.PaymentDeferred
            ? (order.Total ?? order.Subtotal) - tenders.Sum(tender => tender.Amount) + owedLater
            : owedLater;
        var returned = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var attemptId in order.ReturnedPaymentAttemptIds ?? [])
        {
            if (await _attempts.FindByIdAsync(attemptId, cancellationToken) is { } attempt)
            {
                returned[attemptId] = attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount;
            }
        }

        var atRisk = promised + returned.Values.Sum();

        if (atRisk <= 0m)
        {
            return kept;
        }

        var ledger = await ListLedgerAsync(order, cancellationToken);

        // A returned payment the ledger knows is owed there again, and may have been paid since. One it doesn't is gone.
        var gone = returned.Where(payment => !ledger.Exists(transaction => transaction.Events.Any(entry => entry.PaymentAttemptId == payment.Key))).Sum(payment => payment.Value);
        var owed = ledger.Count == 0 && !order.IsPaymentCollected ? promised : ledger.Sum(transaction => transaction.OutstandingAmount);

        // What the store waived or wrote off never came in either. A refund put back on what is owed is taken off its invoice
        // that way too, and counts once.
        var adjusted = ledger.Sum(GetTakenOff);
        var waived = adjusted > 0m ? Math.Max(0m, adjusted - await GetPutBackAsync(order, owedLater, cancellationToken)) : 0m;

        var unpaid = Math.Min(owed + waived, atRisk - gone);

        return kept - gone - (unpaid > 0m ? Math.Max(0m, unpaid - await GetPaidByPlansAsync(order, cancellationToken)) : 0m);
    }

    // What was taken off a debt without being paid. A credit on an invoice is for what the order's checkout already took off its
    // total, such as a promotion code.
    private static decimal GetTakenOff(Transaction transaction)
        => string.Equals(transaction.ReferenceType, CheckoutReferenceTypes.Order, StringComparison.Ordinal)
            ? transaction.AmountAdjusted
            : Math.Max(0m, transaction.AmountAdjusted - (transaction.Events ?? []).Where(entry => entry.AdjustmentKind == TransactionAdjustmentKind.Credit).Sum(entry => entry.Amount ?? 0m));

    // What the ledger has of the order: what was owed for the order itself, and for its checkout, such as on an invoice another
    // module made for it. The later cycles of a recurring plan still point at the order that started it, and aren't owed for it.
    private async Task<List<Transaction>> ListLedgerAsync(Order order, CancellationToken cancellationToken)
    {
        var ofOrder = (await _transactions.PageAsync(1, MaxOrderTransactions, new TransactionQuery
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, cancellationToken)).Entries;
        var ofCheckout = string.IsNullOrEmpty(order.CheckoutSessionId)
            ? []
            : await _transactions.GetByCheckoutSessionAsync(order.CheckoutSessionId, cancellationToken) ?? [];

        return [.. ofOrder.Concat(ofCheckout)
            .DistinctBy(transaction => transaction.ItemId)
            .Where(transaction => transaction.Recurrence is not { CycleNumber: > 1 })];
    }

    // What came in through an installment plan that replaced what the order owed, and wasn't given back: its payments name the
    // order they are for.
    private async Task<decimal> GetPaidByPlansAsync(Order order, CancellationToken cancellationToken)
        => (await _transactions.GetByParentReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, cancellationToken) ?? []).Sum(payment => Math.Max(0m, payment.AmountPaid - payment.AmountRefunded));

    // What refunds put back on what is owed later, rather than on a gift card or a card: what the checkout put there less what
    // is left of it.
    private async Task<decimal> GetPutBackAsync(Order order, decimal owedLater, CancellationToken cancellationToken)
    {
        if (owedLater <= 0m || string.IsNullOrEmpty(order.CheckoutSessionId))
        {
            return 0m;
        }

        var left = (await _tenders.GetRedeemedAsync(order.CheckoutSessionId, cancellationToken))
            .Where(hold => IsOwedLater(hold.ProviderKey))
            .Sum(hold => hold.Amount - hold.ReturnedAmount);

        return Math.Max(0m, owedLater - left);
    }

    private bool IsOwedLater(OrderTender tender)
        => IsOwedLater(tender.ProviderKey);

    private bool IsOwedLater(string providerKey)
        => _tenderProviders.Any(provider => provider is DeferredBalanceTenderProviderBase && string.Equals(provider.Key, providerKey, StringComparison.Ordinal));
}
