using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Releases a site bought with a promise to pay once what it was bought for is paid: the transaction of the site's
/// obligation is paid, or the installment plan that replaced it received every payment. The payment handler runs it
/// when a transaction is paid, and staff can run it again from the provisioning list.
/// </summary>
public sealed class TenantProvisioningPaymentRelease
{
    private const string EndedSubscriptionError = "The subscription this site was bought with ended before the site was built, so it was not created.";
    internal const string EndedSubscriptionOfSiteError = "The subscription this site was bought with has ended, but the site exists and is not recorded with it. Check it under Tenants. If it is this customer's site, use 'Mark as created', which suspends it.";
    private const string UnpayableError = "The balance this site was bought with was canceled or written off before it was paid, so the site was not created.";
    private const string StaffAbandonedError = "Staff gave up this site before its payment arrived, so it was not created.";

    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly ITransactionStore _transactionStore;
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly IInstallmentPlanStore _planStore;
    private readonly IPaymentIssueRecorder _issues;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningPaymentRelease"/> class.
    /// </summary>
    /// <param name="jobStore">The provisioning job store.</param>
    /// <param name="transactionStores">The transaction store, when the Transactions feature is on. Without it nothing is bought with a
    /// promise to pay, so no payment is found.</param>
    /// <param name="subscriptionManager">The subscription manager.</param>
    /// <param name="planStores">The installment plan store, when the Installment Plans feature is on.</param>
    /// <param name="issues">Records a payment that arrived for a site that is no longer built, for staff to refund.</param>
    /// <param name="clock">The clock.</param>
    public TenantProvisioningPaymentRelease(
        ITenantProvisioningJobStore jobStore,
        IEnumerable<ITransactionStore> transactionStores,
        ISubscriptionManager subscriptionManager,
        IEnumerable<IInstallmentPlanStore> planStores,
        IPaymentIssueRecorder issues,
        IClock clock)
    {
        _jobStore = jobStore;
        _transactionStore = transactionStores.FirstOrDefault();
        _subscriptionManager = subscriptionManager;
        _planStore = planStores.FirstOrDefault();
        _issues = issues;
        _clock = clock;
    }

    /// <summary>
    /// Releases the site a transaction that was just paid pays for: directly, or as the last payment of an installment
    /// plan that replaced the site's transaction.
    /// </summary>
    /// <param name="paid">The transaction that was just paid.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the job was checked.</returns>
    public async Task ReleaseForPaymentAsync(Transaction paid, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paid);

        if (!string.IsNullOrEmpty(paid.CheckoutSessionId))
        {
            await TryReleaseAsync(await _jobStore.GetByCheckoutSessionAsync(paid.CheckoutSessionId, cancellationToken), paid, cancellationToken);
        }

        // An installment payment carries no checkout of the site; the plan it belongs to names the transaction it replaced.
        if (await GetPlanSourceCheckoutAsync(paid, cancellationToken) is not { } sourceCheckoutSessionId)
        {
            return;
        }

        await TryReleaseAsync(await _jobStore.GetByCheckoutSessionAsync(sourceCheckoutSessionId, cancellationToken), paid, cancellationToken);
    }

    /// <summary>
    /// Gives up the site a transaction pays for once nothing left can pay for it: the site's balance was canceled with no
    /// installment plan still running in its place, or written off. Without this the site's name, prefix and hosts were held
    /// for an order nobody can pay any more, including a site bought once, which has no subscription to end.
    /// </summary>
    /// <param name="changed">A transaction that was canceled or written off: the site's own, or a payment of the installment
    /// plan that replaced it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a waiting job was given up.</returns>
    public async Task<bool> AbandonUnpayableAsync(Transaction changed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changed);

        var checkoutSessionId = string.IsNullOrEmpty(changed.CheckoutSessionId)
            ? await GetPlanSourceCheckoutAsync(changed, cancellationToken)
            : changed.CheckoutSessionId;

        if (string.IsNullOrEmpty(checkoutSessionId) ||
            await _jobStore.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken) is not { Status: TenantProvisioningStatus.AwaitingPayment } job)
        {
            return false;
        }

        var subscriptions = await _subscriptionManager.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken);

        if (await CanStillBePaidAsync(checkoutSessionId, subscriptions, cancellationToken))
        {
            return false;
        }

        await GiveUpAsync(job, UnpayableError, cancellationToken);

        return true;
    }

    /// <summary>
    /// Gives up a job that waits for its payment at staff's request, so the name, prefix and hosts held for it are free.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the job was waiting for its payment and was given up.</returns>
    public async Task<bool> AbandonAwaitingPaymentAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        if (job is not { Status: TenantProvisioningStatus.AwaitingPayment })
        {
            return false;
        }

        await GiveUpAsync(job, StaffAbandonedError, cancellationToken);

        return true;
    }

    /// <summary>
    /// Queues a job that waits for its payment, when what the site was bought for is paid.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the job was queued.</returns>
    public Task<bool> TryReleaseAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
        => TryReleaseAsync(job, justPaid: null, cancellationToken);

    /// <summary>
    /// Gives up the site a subscription's checkout is waiting to be paid for, once that subscription has ended. Its name,
    /// prefix and hosts are held for it until then, and a site built after its subscription ended would run with nothing
    /// left to suspend it.
    /// </summary>
    /// <param name="subscription">The subscription that changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a waiting job was given up.</returns>
    public async Task<bool> AbandonEndedAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        if (string.IsNullOrEmpty(subscription.CheckoutSessionId) ||
            await _jobStore.GetByCheckoutSessionAsync(subscription.CheckoutSessionId, cancellationToken) is not { Status: TenantProvisioningStatus.AwaitingPayment } job)
        {
            return false;
        }

        // The subscription that changed is read as it is now, whatever the store still returns for it.
        var subscriptions = (await _subscriptionManager.GetByCheckoutSessionAsync(subscription.CheckoutSessionId, cancellationToken))
            .Select(candidate => string.Equals(candidate.ItemId, subscription.ItemId, StringComparison.Ordinal) ? subscription : candidate)
            .ToArray();

        if (!HaveEnded(subscriptions, _clock.UtcNow))
        {
            return false;
        }

        await AbandonAsync(job, cancellationToken);

        return true;
    }

    /// <summary>
    /// Whether every subscription a site was bought with has ended: expired, or canceled with no paid time left. A site
    /// bought once, with no subscription, never has.
    /// </summary>
    /// <param name="subscriptions">The subscriptions of the checkout the site was bought with.</param>
    /// <param name="utcNow">The current time.</param>
    internal static bool HaveEnded(IReadOnlyCollection<Subscription> subscriptions, DateTime utcNow)
        => subscriptions is { Count: > 0 } &&
            subscriptions.All(subscription => subscription.Status == SubscriptionStatus.Expired ||
                (subscription.Status == SubscriptionStatus.Canceled && !subscription.IsCurrent(utcNow)));

    private async Task<bool> TryReleaseAsync(TenantProvisioningJob job, Transaction justPaid, CancellationToken cancellationToken)
    {
        if (job is null || string.IsNullOrEmpty(job.CheckoutSessionId))
        {
            return false;
        }

        var givenUpUnpaid = job.Status == TenantProvisioningStatus.Abandoned && IsGivenUpUnpaid(job);

        if (job.Status != TenantProvisioningStatus.AwaitingPayment && !(givenUpUnpaid && justPaid is not null))
        {
            return false;
        }

        var subscriptions = await _subscriptionManager.GetByCheckoutSessionAsync(job.CheckoutSessionId, cancellationToken);

        // A payment for a site given up before it was paid is kept, and nothing is delivered for it: its subscription
        // ended, its balance was canceled, or staff gave it up. Staff must see it to refund it or apply it by hand.
        if (givenUpUnpaid)
        {
            if (PaysForSiteOf(justPaid, job, subscriptions))
            {
                await RecordPaidAfterGivenUpAsync(justPaid, job, HaveEnded(subscriptions, _clock.UtcNow), cancellationToken);
            }

            return false;
        }

        // A late payment for a subscription that already ended built a site that nothing suspended afterwards: the
        // transition that ended the subscription found no site to suspend, and none follows it.
        if (HaveEnded(subscriptions, _clock.UtcNow))
        {
            await AbandonAsync(job, cancellationToken);

            if (justPaid is not null && PaysForSiteOf(justPaid, job, subscriptions))
            {
                await RecordPaidAfterGivenUpAsync(justPaid, job, haveEnded: true, cancellationToken);
            }

            return false;
        }

        if (!await IsPaidForAsync(job.CheckoutSessionId, subscriptions, justPaid, cancellationToken))
        {
            return false;
        }

        job.Status = TenantProvisioningStatus.Pending;
        job.NextAttemptUtc = null;
        job.UpdatedUtc = _clock.UtcNow;

        await _jobStore.UpdateAsync(job, cancellationToken);

        return true;
    }

    /// <summary>
    /// Gives up a job whose site's subscription ended before the site was built: it is never built, and the secret it kept
    /// for the site's administrator is dropped.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="utcNow">The current time.</param>
    /// <param name="siteExists">
    /// Whether a site is there all the same, which a person has to judge: nothing shows that the job finished it, or somebody
    /// disabled it.
    /// </param>
    internal static void MarkSubscriptionEnded(TenantProvisioningJob job, DateTime utcNow, bool siteExists = false)
        => MarkGivenUp(job, siteExists ? EndedSubscriptionOfSiteError : EndedSubscriptionError, utcNow);

    // A job given up before its site was paid for: never built, and the secret it kept for the site's administrator dropped.
    private static void MarkGivenUp(TenantProvisioningJob job, string reason, DateTime utcNow)
    {
        job.Status = TenantProvisioningStatus.Abandoned;
        job.NextAttemptUtc = null;
        job.ProtectedAdminPassword = null;
        job.LastError = reason;
        job.UpdatedUtc = utcNow;
    }

    // Given up by this service before its site was paid for, rather than after failing to build a paid site.
    private static bool IsGivenUpUnpaid(TenantProvisioningJob job)
        => job.LastError is EndedSubscriptionError or EndedSubscriptionOfSiteError or UnpayableError or StaffAbandonedError;

    // The transaction pays for the job's site: the site's own obligation of its checkout, or a payment of an installment plan
    // that replaced it (which carries no checkout of the site).
    private static bool PaysForSiteOf(Transaction transaction, TenantProvisioningJob job, IReadOnlyCollection<Subscription> subscriptions)
        => !string.Equals(transaction.CheckoutSessionId, job.CheckoutSessionId, StringComparison.Ordinal) || PaysForSite(transaction, subscriptions);

    private Task<bool> RecordPaidAfterGivenUpAsync(Transaction paid, TenantProvisioningJob job, bool haveEnded, CancellationToken cancellationToken)
        => _issues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentNotApplied,
            Message = (job.LastError == EndedSubscriptionOfSiteError, haveEnded) switch
            {
                (true, true) => $"A payment arrived for the site '{job.TenantName}', whose subscription has ended. The site exists. Refund the payment or apply it by hand.",
                (true, false) => $"A payment arrived for the site '{job.TenantName}', which exists but is not recorded for its customer. Don't refund it. Check the site under Tenants, enable it if it is off, and close its job with 'Mark as created'.",
                _ => $"A payment arrived for the site '{job.TenantName}', which was given up before it was paid for, so the site was not created. Refund the payment or create the site by hand.",
            },
            Error = job.LastError,
            ReferenceType = "Transaction",
            ReferenceId = paid.ItemId,
            Amount = paid.AmountPaid > 0m ? paid.AmountPaid : paid.TotalAmount,
            Currency = paid.Currency,
        }, cancellationToken);

    private async Task GiveUpAsync(TenantProvisioningJob job, string reason, CancellationToken cancellationToken)
    {
        MarkGivenUp(job, reason, _clock.UtcNow);

        await _jobStore.UpdateAsync(job, cancellationToken);
    }

    // The checkout of the transaction an installment plan replaced, for a payment of that plan; otherwise null.
    private async Task<string> GetPlanSourceCheckoutAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        if (_planStore is null ||
            !string.Equals(transaction.ReferenceType, SubscriptionConstants.InstallmentPlans.ReferenceType, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(transaction.ReferenceId) ||
            await _planStore.FindByIdAsync(transaction.ReferenceId, cancellationToken) is not { } plan ||
            string.IsNullOrEmpty(plan.SourceTransactionId) ||
            _transactionStore is null ||
            await _transactionStore.FindByIdAsync(plan.SourceTransactionId, cancellationToken) is not { } source ||
            string.IsNullOrEmpty(source.CheckoutSessionId))
        {
            return null;
        }

        return source.CheckoutSessionId;
    }

    // Whether something can still pay for the site: a transaction of its obligation that is owed, being collected or paid, or
    // a canceled one an installment plan that is still running replaced. When no such transaction is found the site is not
    // given up, since what pays for it can't be told.
    private async Task<bool> CanStillBePaidAsync(string checkoutSessionId, IReadOnlyCollection<Subscription> subscriptions, CancellationToken cancellationToken)
    {
        var found = false;

        foreach (var transaction in await GetTransactionsAsync(checkoutSessionId, cancellationToken))
        {
            if (!PaysForSite(transaction, subscriptions))
            {
                continue;
            }

            found = true;

            switch (transaction.Status)
            {
                case TransactionStatus.Abandoned:
                case TransactionStatus.Refunded:
                    continue;

                case TransactionStatus.Canceled:
                    if (_planStore is not null &&
                        (await _planStore.GetBySourceTransactionAsync(transaction.ItemId, cancellationToken)).Any(plan => plan.Status != InstallmentPlanStatus.Canceled))
                    {
                        return true;
                    }

                    continue;

                default:
                    return true;
            }
        }

        return !found;
    }

    private async Task<IReadOnlyCollection<Transaction>> GetTransactionsAsync(string checkoutSessionId, CancellationToken cancellationToken)
        => _transactionStore is null ? [] : await _transactionStore.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken);

    private async Task AbandonAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        MarkSubscriptionEnded(job, _clock.UtcNow);

        await _jobStore.UpdateAsync(job, cancellationToken);
    }

    // The site's obligation is paid: its transaction is, or the installment plan that replaced it got every payment. The
    // transaction being paid right now counts as paid, since the store and the plan may be updated after it.
    private async Task<bool> IsPaidForAsync(string checkoutSessionId, IReadOnlyCollection<Subscription> subscriptions, Transaction justPaid, CancellationToken cancellationToken)
    {
        if (justPaid is not null &&
            string.Equals(justPaid.CheckoutSessionId, checkoutSessionId, StringComparison.Ordinal) &&
            PaysForSite(justPaid, subscriptions))
        {
            return true;
        }

        foreach (var transaction in await GetTransactionsAsync(checkoutSessionId, cancellationToken))
        {
            if (!PaysForSite(transaction, subscriptions))
            {
                continue;
            }

            if (transaction.Status == TransactionStatus.Paid)
            {
                return true;
            }

            if (transaction.Status == TransactionStatus.Canceled && _planStore is not null)
            {
                var plans = await _planStore.GetBySourceTransactionAsync(transaction.ItemId, cancellationToken);

                if (plans.Any(plan => plan.Status == InstallmentPlanStatus.Completed ||
                    (plan.Status is InstallmentPlanStatus.Active or InstallmentPlanStatus.PastDue &&
                        plan.Payments.Count > 0 &&
                        plan.Payments.All(payment => payment.Status == InstallmentPaymentStatus.Paid ||
                            (justPaid is not null && string.Equals(payment.TransactionId, justPaid.ItemId, StringComparison.Ordinal))))))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Pay Later records one transaction per obligation of the checkout. A site sold with a plan is paid for by the plan's
    // own obligation, not by a sign-up fee or a small item next to it; a site sold once, with no plan, by the one-time
    // obligation.
    private static bool PaysForSite(Transaction transaction, IReadOnlyCollection<Subscription> subscriptions)
        => subscriptions.Count > 0
            ? subscriptions.Any(subscription => SubscriptionFirstPaymentTransactionHandler.PaysFor(transaction, subscription))
            : string.Equals(transaction.ObligationId, CheckoutObligations.OneTime, StringComparison.Ordinal);
}
