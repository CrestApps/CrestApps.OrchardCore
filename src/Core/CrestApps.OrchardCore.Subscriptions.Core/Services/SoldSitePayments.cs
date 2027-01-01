using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Tells whether a customer paid anything for a site that staff give up, or can have, so staff are left that money to look at.
/// </summary>
/// <remarks>
/// It doesn't tell how much. A purchase can be paid with several charges, gift cards, invoices and installments, and be
/// refunded here or at the payment provider, and the modules that own those know what is left to refund.
/// </remarks>
public sealed class SoldSitePayments
{
    // The newest of one customer. A plan has 120 payments at most.
    private const int MaxInstallmentsRead = 500;

    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutTenderLedger _tenderLedger;
    private readonly IEnumerable<ICheckoutTenderProvider> _tenderProviders;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly ITransactionStore _transactionStore;
    private readonly IInstallmentPlanStore _planStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSitePayments"/> class.
    /// </summary>
    /// <param name="attemptStore">The payments made at a checkout.</param>
    /// <param name="tenderLedger">The gift cards and other balances a checkout was paid with.</param>
    /// <param name="tenderProviders">The kinds of balances, which tell one that holds money from one that is owed later.</param>
    /// <param name="providerResolver">The payment providers, which tell a payment from a promise to pay.</param>
    /// <param name="transactionStores">The transaction store, when the Transactions feature is on.</param>
    /// <param name="planStores">The installment plan store, when the Installment Plans feature is on.</param>
    public SoldSitePayments(
        IPaymentAttemptStore attemptStore,
        ICheckoutTenderLedger tenderLedger,
        IEnumerable<ICheckoutTenderProvider> tenderProviders,
        ICheckoutPaymentProviderResolver providerResolver,
        IEnumerable<ITransactionStore> transactionStores,
        IEnumerable<IInstallmentPlanStore> planStores)
    {
        _attemptStore = attemptStore;
        _tenderLedger = tenderLedger;
        _tenderProviders = tenderProviders;
        _providerResolver = providerResolver;
        _transactionStore = transactionStores.FirstOrDefault();
        _planStore = planStores.FirstOrDefault();
    }

    /// <summary>
    /// Whether anything was paid for a checkout, at the checkout itself or since, whatever was refunded. A subscription the
    /// payment provider bills counts as paid: the provider charges it by itself, such as when its free trial ends.
    /// </summary>
    /// <param name="checkoutSessionId">The checkout the site was sold with.</param>
    /// <param name="subscriptions">The subscriptions that checkout started.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> HasAnyAsync(string checkoutSessionId, IReadOnlyCollection<Subscription> subscriptions, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(checkoutSessionId))
        {
            // Nothing tells what was paid for it, so staff are asked to look.
            return true;
        }

        // The balances the checkout left.
        var transactions = _transactionStore is null ? [] : await _transactionStore.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken);

        return subscriptions.Any(subscription => !OfflineSubscriptionBilling.IsOffline(subscription, _providerResolver)) ||
            (await _attemptStore.GetBySessionAsync(checkoutSessionId, cancellationToken)).Any(attempt => IsPayment(attempt, transactions)) ||
            (await _tenderLedger.GetRedeemedAsync(checkoutSessionId, cancellationToken)).Any(IsPayment) ||
            await HasPaidLaterAsync(transactions, cancellationToken);
    }

    // A promise to pay later succeeds too, and collects nothing. When its payment method was turned off since, the balance it
    // left tells it from a payment.
    private bool IsPayment(PaymentAttempt attempt, IReadOnlyCollection<Transaction> transactions)
    {
        if (attempt.State != PaymentAttemptState.Succeeded || attempt.IsSuperseded || attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount <= 0m)
        {
            return false;
        }

        var defers = string.IsNullOrEmpty(attempt.ProviderKey) ? null : _providerResolver.GetProvider(attempt.ProviderKey)?.Capabilities?.DefersPayment;

        return !(defers ?? transactions.Any(transaction => string.Equals(transaction.ObligationId, attempt.ObligationId, StringComparison.Ordinal)));
    }

    // What was put on an account is owed on a balance of the checkout, and nothing was paid yet. Nothing recorded tells that from a
    // gift card once its feature was turned off, so staff are asked to look then: money that nobody looks for is worse.
    private bool IsPayment(CheckoutTenderHold hold)
        => _tenderProviders.FirstOrDefault(provider => string.Equals(provider.Key, hold.ProviderKey, StringComparison.Ordinal))?.DefersPayment != true;

    // Whether anything was paid on the balances the checkout left, or on the installment plans that replaced them.
    private async Task<bool> HasPaidLaterAsync(IReadOnlyCollection<Transaction> transactions, CancellationToken cancellationToken)
    {
        foreach (var transaction in transactions)
        {
            if (transaction.AmountPaid > 0m || await HasPaidInstallmentAsync(transaction, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    // An installment that is paid in part isn't marked as paid, so its own transaction is read.
    private async Task<bool> HasPaidInstallmentAsync(Transaction replaced, CancellationToken cancellationToken)
    {
        if (_planStore is null)
        {
            return replaced.Status == TransactionStatus.Canceled && await HasPaidInstallmentForSameAsync(replaced, cancellationToken);
        }

        foreach (var payment in (await _planStore.GetBySourceTransactionAsync(replaced.ItemId, cancellationToken)).SelectMany(plan => plan.Payments))
        {
            if (payment.Status == InstallmentPaymentStatus.Paid ||
                (!string.IsNullOrEmpty(payment.TransactionId) && await _transactionStore.FindByIdAsync(payment.TransactionId, cancellationToken) is { AmountPaid: > 0m }))
            {
                return true;
            }
        }

        return false;
    }

    // With Installment Plans off, the plan that replaced a balance can't be read. Its payments still name the customer, and what
    // the balance was for. That can be another purchase of the same thing too, and staff look before they refund.
    private async Task<bool> HasPaidInstallmentForSameAsync(Transaction replaced, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(replaced.OwnerId))
        {
            return false;
        }

        var installments = await _transactionStore.PageAsync(1, MaxInstallmentsRead, new TransactionQuery
        {
            OwnerId = replaced.OwnerId,
            OwnerKind = replaced.OwnerKind,
            ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType,
        }, cancellationToken);

        return installments.Entries.Any(installment => installment.AmountPaid > 0m &&
            (Names(installment, replaced.ReferenceType, replaced.ReferenceId) || Names(installment, replaced.ParentReferenceType, replaced.ParentReferenceId)));
    }

    // Whether a payment is for that record. An installment names what its plan pays for as its parent.
    private static bool Names(Transaction installment, string referenceType, string referenceId)
        => !string.IsNullOrEmpty(referenceId) &&
            string.Equals(installment.ParentReferenceType, referenceType, StringComparison.Ordinal) &&
            string.Equals(installment.ParentReferenceId, referenceId, StringComparison.Ordinal);
}
