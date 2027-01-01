using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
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

    private readonly ITransactionStore _transactions;
    private readonly IPaymentAttemptStore _attempts;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeptOrderMoneyService"/> class.
    /// </summary>
    /// <param name="transactions">The ledger, with what was owed and paid for the order.</param>
    /// <param name="attempts">The payment attempts, with what a payment the bank returned was for.</param>
    public KeptOrderMoneyService(
        ITransactionStore transactions,
        IPaymentAttemptStore attempts)
    {
        _transactions = transactions;
        _attempts = attempts;
    }

    /// <summary>
    /// Returns what the store kept of an order, in the order's currency: its total less what it gave back and what never came
    /// in. That is what was still owed or waived when the order was canceled, of what was promised (the account's terms, a
    /// payment later) or returned by the payer's bank.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<decimal> GetAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var total = order.Total ?? order.Subtotal;
        var tenders = order.Tenders ?? [];
        var promised = order.PaymentDeferred
            ? total - tenders.Where(tender => !IsTerms(tender)).Sum(tender => tender.Amount)
            : tenders.Where(IsTerms).Sum(tender => tender.Amount);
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
            return total - order.RefundedAmount;
        }

        var ledger = (await _transactions.PageAsync(1, MaxOrderTransactions, new TransactionQuery
        {
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
        }, cancellationToken)).Entries.ToList();

        // A returned payment the ledger knows is owed there again, and may have been paid since. One it doesn't is gone.
        var gone = returned.Where(payment => !ledger.Exists(transaction => transaction.Events.Any(entry => entry.PaymentAttemptId == payment.Key))).Sum(payment => payment.Value);
        var owed = ledger.Count == 0 && !order.IsPaymentCollected ? promised : ledger.Sum(transaction => transaction.OutstandingAmount);

        // What the store waived or wrote off never came in either. A refund put back on the account's terms is taken off the
        // invoice that way too, and counts once.
        var putBack = (order.Refunds ?? [])
            .Where(refund => refund.RefundId?.StartsWith(OrderConstants.TenderRefundPrefix, StringComparison.Ordinal) == true)
            .Sum(refund => refund.Amount);
        var waived = Math.Max(0m, ledger.Sum(transaction => transaction.AmountAdjusted) - putBack);

        return total - order.RefundedAmount - gone - Math.Min(owed + waived, atRisk - gone);
    }

    private static bool IsTerms(OrderTender tender)
        => string.Equals(tender.ProviderKey, B2BAccountsConstants.TermsTenderKey, StringComparison.Ordinal);
}
