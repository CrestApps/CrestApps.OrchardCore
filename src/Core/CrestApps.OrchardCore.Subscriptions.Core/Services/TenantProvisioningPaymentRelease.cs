using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions;
using OrchardCore.Environment.Shell;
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
    private const string StaffAbandonedRefusedError = "Staff gave up this site after it was refused, so it was not created.";

    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly ITransactionStore _transactionStore;
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly IInstallmentPlanStore _planStore;
    private readonly IPaymentIssueRecorder _issues;
    private readonly SoldSitePayments _payments;
    private readonly IShellHost _shellHost;
    private readonly SoldChildTenants _children;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningPaymentRelease"/> class.
    /// </summary>
    /// <param name="jobStore">The provisioning job store.</param>
    /// <param name="transactionStores">The transaction store, when the Transactions feature is on. Without it nothing is bought with a
    /// promise to pay, so no payment is found.</param>
    /// <param name="subscriptionManager">The subscription manager.</param>
    /// <param name="planStores">The installment plan store, when the Installment Plans feature is on.</param>
    /// <param name="issues">Records a payment for a site that is no longer built, for staff to refund.</param>
    /// <param name="payments">Tells whether anything was paid toward a site that is given up.</param>
    /// <param name="shellHost">The shell host, which holds the sites that exist.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    public TenantProvisioningPaymentRelease(
        ITenantProvisioningJobStore jobStore,
        IEnumerable<ITransactionStore> transactionStores,
        ISubscriptionManager subscriptionManager,
        IEnumerable<IInstallmentPlanStore> planStores,
        IPaymentIssueRecorder issues,
        SoldSitePayments payments,
        IShellHost shellHost,
        IClock clock,
        SoldChildTenants children = null)
    {
        _jobStore = jobStore;
        _transactionStore = transactionStores.FirstOrDefault();
        _subscriptionManager = subscriptionManager;
        _planStore = planStores.FirstOrDefault();
        _issues = issues;
        _payments = payments;
        _shellHost = shellHost;
        _children = children;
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
            await TryReleaseAsync(await _jobStore.GetByCheckoutSessionAsync(paid.CheckoutSessionId, cancellationToken), paid, paid, cancellationToken);
        }

        // An installment payment carries no checkout of the site; the plan it belongs to names the transaction it replaced.
        if (await GetPlanSourceAsync(paid, cancellationToken) is not { } replaced)
        {
            return;
        }

        await TryReleaseAsync(await _jobStore.GetByCheckoutSessionAsync(replaced.CheckoutSessionId, cancellationToken), paid, replaced, cancellationToken);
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
            ? (await GetPlanSourceAsync(changed, cancellationToken))?.CheckoutSessionId
            : changed.CheckoutSessionId;

        if (string.IsNullOrEmpty(checkoutSessionId) ||
            await _jobStore.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken) is not { Status: TenantProvisioningStatus.AwaitingPayment } job)
        {
            return false;
        }

        var purchase = await _subscriptionManager.GetByCheckoutSessionAsync(checkoutSessionId, cancellationToken);

        return !await CanStillBePaidAsync(checkoutSessionId, GetSubscriptionsOfSite(job, purchase), cancellationToken) &&
            await GiveUpAsync(job, purchase, UnpayableError, canStay: false, cancellationToken) != SiteReleaseResult.IssueNotRecorded;
    }

    /// <summary>
    /// Gives up, at staff's request, a job that waits for its payment, or one whose site was refused and waits for a person,
    /// so the name, prefix and hosts held for it are free.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it.</returns>
    /// <remarks>
    /// The payment is looked for first, since it can have been recorded while nothing here was told of it. A site that waits
    /// for its payment and is paid for is queued instead. Giving up a site its customer paid anything for records a payment
    /// issue, saved together with the job, that asks staff to refund them. Nothing is refunded by itself, and neither the
    /// balance nor the subscription the site was sold with is changed. The caller saves the session.
    /// </remarks>
    public async Task<SiteAbandonResult> AbandonByStaffAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        if (job is not ({ Status: TenantProvisioningStatus.AwaitingPayment } or { IsWaitingForPerson: true }))
        {
            return SiteAbandonResult.NotAllowed;
        }

        if (HasOwnSite(job) || (_children is { IsAvailable: true } && await HasSiteAsync(job, cancellationToken)))
        {
            return SiteAbandonResult.SiteExists;
        }

        // Queues it when what the site itself costs is paid: a part payment, or a sign-up fee, doesn't release it. Looking for the
        // payment also gives up a site whose subscription has ended.
        switch (await ReleaseByStaffAsync(job, cancellationToken))
        {
            case SiteReleaseResult.Queued:
                return SiteAbandonResult.Queued;

            case SiteReleaseResult.Abandoned:
                return SiteAbandonResult.Abandoned;

            case SiteReleaseResult.AbandonedWithIssue:
                return SiteAbandonResult.AbandonedWithIssue;

            case SiteReleaseResult.IssueNotRecorded:
                return SiteAbandonResult.IssueNotRecorded;
        }

        return await GiveUpAsync(
            job,
            await GetPurchaseAsync(job, cancellationToken),
            job.IsWaitingForPerson ? StaffAbandonedRefusedError : StaffAbandonedError,
            canStay: true,
            cancellationToken) switch
        {
            SiteReleaseResult.Abandoned => SiteAbandonResult.Abandoned,
            SiteReleaseResult.AbandonedWithIssue => SiteAbandonResult.AbandonedWithIssue,
            _ => SiteAbandonResult.IssueNotRecorded,
        };
    }

    /// <summary>
    /// Returns the tenant that has the name of a job's site, unless it is another job's: the leftover of a setup that failed, or
    /// a site somebody made by hand. Giving the job up leaves it as it is, so the name, prefix and hosts stay taken.
    /// </summary>
    /// <param name="job">The job, not recorded as created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tenant, or <see langword="null"/> when there is none.</returns>
    public async Task<ShellSettings> FindTenantAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (!_shellHost.TryGetSettings(job.TenantName, out var tenant))
        {
            return null;
        }

        if (IsSavedBy(tenant, job))
        {
            return tenant;
        }

        // A tenant names the job that saved it. One sold before it did is told by the job that created it, unless that one's
        // subscription names a tenant that is gone.
        var isFree = string.IsNullOrEmpty(tenant[SubscriptionConstants.ProvisioningJobSetting]) &&
            (await _jobStore.GetByTenantNameAsync(tenant.Name, cancellationToken) is not { } earlier ||
            (!string.IsNullOrEmpty(earlier.SubscriptionId) &&
                await _subscriptionManager.FindByIdAsync(earlier.SubscriptionId, cancellationToken) is { } subscription &&
                subscription.Entitlements.Any(entitlement => TenantProvisioningFollowUp.NamesReplacedSite(entitlement, earlier, tenant))));

        return isFree ? tenant : null;
    }

    /// <summary>
    /// Queues, at staff's request, a job that waits for its payment, when what the site was bought for is paid. The caller saves
    /// the session.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of it.</returns>
    public Task<SiteReleaseResult> ReleaseByStaffAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
        => TryReleaseAsync(job, justPaid: null, paidFor: null, cancellationToken);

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
            // A refused site that waits for a person is given up by its next hourly check. That check can hold the job right now,
            // and a conflict here would undo the change of the subscription too.
            return false;
        }

        // The subscription that changed is read as it is now, whatever the store still returns for it.
        var subscriptions = (await _subscriptionManager.GetByCheckoutSessionAsync(subscription.CheckoutSessionId, cancellationToken))
            .Select(candidate => string.Equals(candidate.ItemId, subscription.ItemId, StringComparison.Ordinal) ? subscription : candidate)
            .ToArray();

        return HaveEnded(GetSubscriptionsOfSite(job, subscriptions), _clock.UtcNow) &&
            await GiveUpAsync(job, subscriptions, EndedSubscriptionError, canStay: false, cancellationToken) != SiteReleaseResult.IssueNotRecorded;
    }

    /// <summary>
    /// Gives up a job of any status whose site was never recorded, once the subscription it was bought with has ended.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="siteExists">Whether a site of its name is there all the same, which a person has to judge.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the refund could not be recorded, so the job stays as it was.</returns>
    internal async Task<bool> GiveUpEndedAsync(TenantProvisioningJob job, bool siteExists, CancellationToken cancellationToken)
        => await GiveUpAsync(
            job,
            await GetPurchaseAsync(job, cancellationToken),
            siteExists ? EndedSubscriptionOfSiteError : EndedSubscriptionError,
            canStay: true,
            cancellationToken) != SiteReleaseResult.IssueNotRecorded;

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

    // justPaid is the payment that arrived, and paidFor what it pays: itself, or the balance its installment plan replaced.
    private async Task<SiteReleaseResult> TryReleaseAsync(TenantProvisioningJob job, Transaction justPaid, Transaction paidFor, CancellationToken cancellationToken)
    {
        if (job is null || string.IsNullOrEmpty(job.CheckoutSessionId))
        {
            return SiteReleaseResult.NotPaid;
        }

        var givenUp = job.Status == TenantProvisioningStatus.Abandoned && IsGivenUp(job);

        if (job.Status != TenantProvisioningStatus.AwaitingPayment && !(givenUp && justPaid is not null))
        {
            return SiteReleaseResult.NotPaid;
        }

        var purchase = await _subscriptionManager.GetByCheckoutSessionAsync(job.CheckoutSessionId, cancellationToken);
        var subscriptions = GetSubscriptionsOfSite(job, purchase);

        // A payment for a site that was given up is kept, and nothing is delivered for it: its subscription ended, its
        // balance was canceled, or staff gave it up. Staff must see it to refund it or apply it by hand.
        if (givenUp)
        {
            await RecordPaidAfterGivenUpAsync(justPaid, paidFor, job, purchase, cancellationToken);

            return SiteReleaseResult.NotPaid;
        }

        // A late payment for a subscription that already ended built a site that nothing suspended afterwards: the
        // transition that ended the subscription found no site to suspend, and none follows it.
        if (HaveEnded(subscriptions, _clock.UtcNow))
        {
            // Staff who looked for the payment can try again, and nothing else does.
            var result = await GiveUpAsync(job, purchase, EndedSubscriptionError, canStay: justPaid is null, cancellationToken);

            // The issue about the site covers the payment that arrived.
            if (justPaid is not null && result == SiteReleaseResult.Abandoned)
            {
                await RecordPaidAfterGivenUpAsync(justPaid, paidFor, job, purchase, cancellationToken);
            }

            return result;
        }

        if (!await IsPaidForAsync(job.CheckoutSessionId, subscriptions, justPaid, cancellationToken))
        {
            return SiteReleaseResult.NotPaid;
        }

        job.Status = TenantProvisioningStatus.Pending;
        job.NextAttemptUtc = null;
        job.UpdatedUtc = _clock.UtcNow;

        await _jobStore.UpdateAsync(job, cancellationToken);

        return SiteReleaseResult.Queued;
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

    // A job that is given up: never built, and the secret it kept for the site's administrator dropped.
    private static void MarkGivenUp(TenantProvisioningJob job, string reason, DateTime utcNow)
    {
        job.Status = TenantProvisioningStatus.Abandoned;
        job.NextAttemptUtc = null;
        job.ProtectedAdminPassword = null;
        job.LastError = reason;
        job.EndWait();
        job.UpdatedUtc = utcNow;
    }

    // Given up by this service, rather than after failing to build a paid site. A payment that arrives later pays for nothing.
    private static bool IsGivenUp(TenantProvisioningJob job)
        => job.LastError is EndedSubscriptionError or EndedSubscriptionOfSiteError or UnpayableError or StaffAbandonedError or StaffAbandonedRefusedError;

    // The subscriptions of the checkout the site was bought with. A job recorded long ago can name no checkout.
    private async Task<IReadOnlyCollection<Subscription>> GetPurchaseAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(job.CheckoutSessionId) ? [] : await _subscriptionManager.GetByCheckoutSessionAsync(job.CheckoutSessionId, cancellationToken);

    private static bool BillsAny(IReadOnlyCollection<Subscription> subscriptions, Transaction transaction)
        => subscriptions.Any(subscription => SubscriptionTransactionRenewalFilter.Bills(subscription, transaction));

    /// <summary>
    /// Returns the subscription that bills the plan a checkout was for, which is the one its site was sold with. A checkout
    /// starts one for each billing interval.
    /// </summary>
    /// <param name="purchase">The subscriptions of the checkout.</param>
    /// <returns>The subscription, or <see langword="null"/> when none bills it.</returns>
    internal static Subscription FindSubscriptionOfPlan(IReadOnlyCollection<Subscription> purchase)
        => purchase.FirstOrDefault(subscription => !string.IsNullOrEmpty(subscription.ReferenceVersionId) &&
            subscription.Lines.Any(line => string.Equals(line.ItemId, subscription.ReferenceVersionId, StringComparison.Ordinal)));

    // The subscription the site was sold with. All of the checkout when the job doesn't name that one: an earlier build recorded
    // the first it found.
    private static IReadOnlyCollection<Subscription> GetSubscriptionsOfSite(TenantProvisioningJob job, IReadOnlyCollection<Subscription> purchase)
        => FindSubscriptionOfPlan(purchase) is { } ofSite && string.Equals(ofSite.ItemId, job.SubscriptionId, StringComparison.Ordinal) ? [ofSite] : purchase;

    private async Task RecordPaidAfterGivenUpAsync(Transaction paid, Transaction paidFor, TenantProvisioningJob job, IReadOnlyCollection<Subscription> purchase, CancellationToken cancellationToken)
    {
        var subscriptions = GetSubscriptionsOfSite(job, purchase);

        // The site's own obligation of its checkout, or a later cycle of its subscription.
        var isForSite = PaysForSite(paidFor, subscriptions) || BillsAny(subscriptions, paidFor);

        // A balance is settled too when what is left of it is waived. No payment arrived then.
        var isWaived = string.Equals(paid.SettlementMethod, TransactionsConstants.SettlementMethods.Adjusted, StringComparison.Ordinal);

        // Another subscription of the same checkout, and what else was bought with a site that exists, is due as usual. What was
        // paid before for a site that exists is for that site.
        if (paid.AmountPaid <= 0m ||
            (!isForSite && BillsAny(purchase, paidFor)) ||
            (job.LastError == EndedSubscriptionOfSiteError && (!isForSite || isWaived)))
        {
            return;
        }

        var message = (job.LastError, HaveEnded(subscriptions, _clock.UtcNow)) switch
        {
            _ when isWaived => $"The rest of a balance was waived for the purchase that included the site '{job.TenantName}', which was given up. A part of it had been paid before. If that was for the site, refund it, unless you did already.",

            // Such as a sign-up fee, or what went on the buyer's account, which can be for the site, or another item, which isn't.
            _ when !isForSite => $"A payment arrived for another part of the purchase that included the site '{job.TenantName}'. The site was given up, so it was not created. Check what the payment was for, and refund it only if it was for the site.",
            (EndedSubscriptionOfSiteError, true) => $"A payment arrived for the site '{job.TenantName}', whose subscription has ended. The site exists. Refund the payment or apply it by hand.",
            (EndedSubscriptionOfSiteError, false) => $"A payment arrived for the site '{job.TenantName}', which exists but is not recorded for its customer. Don't refund it. Check the site under Tenants, enable it if it is off, and close its job with 'Mark as created'.",
            (StaffAbandonedRefusedError, _) => $"A payment arrived for the site '{job.TenantName}', which staff had given up. Unless 'Site provisioning' shows it as created by now, refund the payment, and cancel the subscription the site was sold with if it still runs.",
            _ => $"A payment arrived for the site '{job.TenantName}', which was given up before it was paid for, so the site was not created. Refund the payment or create the site by hand.",
        };

        await _issues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentNotApplied,
            Message = message,
            Error = job.LastError,
            ReferenceType = "Transaction",
            ReferenceId = paid.ItemId,

            // What is left of it can't be told here once something was refunded, such as a payment the bank took back since.
            Amount = paid.AmountRefunded > 0m ? null : paid.AmountPaid,
            Currency = paid.Currency,
        }, cancellationToken);
    }

    // Asks staff to refund the customer of a site that is being given up. It names no amount, which would be wrong for a
    // purchase paid with several charges, renewed since, or refunded in part. The job still says why the site was refused.
    private async Task<bool> RecordGivenUpAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => await _issues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.OrderNotDelivered,
            Message = await HasSiteAsync(job, cancellationToken)
                ? $"The site '{job.TenantName}' was given up before it was recorded, and a site with that name exists. Check under Tenants whether it is this customer's. If it is, close its job with 'Mark as created'. If it isn't, check what the customer paid, including renewals and gift cards, refund what they did not get back, and cancel the subscription the site was sold with if it still runs."
                : $"The site '{job.TenantName}' was given up, so it was not created. Unless 'Site provisioning' shows it as created by now, check what its customer paid for it, including renewals and gift cards, refund what they did not get back, and cancel the subscription the site was sold with if it still runs.",
            Error = job.LastError,
            ReferenceType = "CheckoutSession",
            ReferenceId = job.CheckoutSessionId,
        }, cancellationToken);

    /// <summary>
    /// Whether a site with the name of a job's site is set up, by the job or by hand. Another job's doesn't count.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal async Task<bool> HasSiteAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
        => _children is { IsAvailable: true }
            ? (await _children.FindAsync(job, cancellationToken))?.HasSite == true
            : (await FindTenantAsync(job, cancellationToken))?.IsUninitialized() == false;

    // Whether the site this job saved is set up.
    private bool HasOwnSite(TenantProvisioningJob job)
        => _shellHost.TryGetSettings(job.TenantName, out var site) && !site.IsUninitialized() && IsSavedBy(site, job);

    private static bool IsSavedBy(ShellSettings tenant, TenantProvisioningJob job)
        => string.Equals(tenant[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal);

    // Gives the job up, and leaves staff the refund when something was paid for the site: nobody may have (its plan can be free,
    // or deliver before it is paid). When that can't be recorded, the job stays as it was if it can be given up again later.
    // Otherwise the site's name would be held for good, and the log has what was to be recorded.
    private async Task<SiteReleaseResult> GiveUpAsync(
        TenantProvisioningJob job,
        IReadOnlyCollection<Subscription> purchase,
        string reason,
        bool canStay,
        CancellationToken cancellationToken)
    {
        var isRecorded = await _payments.HasAnyAsync(job.CheckoutSessionId, purchase, cancellationToken);

        if (isRecorded && !await RecordGivenUpAsync(job, cancellationToken))
        {
            if (canStay)
            {
                return SiteReleaseResult.IssueNotRecorded;
            }

            isRecorded = false;
        }

        MarkGivenUp(job, reason, _clock.UtcNow);

        await _jobStore.UpdateAsync(job, cancellationToken);

        return isRecorded ? SiteReleaseResult.AbandonedWithIssue : SiteReleaseResult.Abandoned;
    }

    // The transaction an installment plan replaced, for a payment of that plan; otherwise null.
    private async Task<Transaction> GetPlanSourceAsync(Transaction transaction, CancellationToken cancellationToken)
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

        return source;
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
