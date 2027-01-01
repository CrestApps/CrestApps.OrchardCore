using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Controllers;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Issue 1799: staff can give up a paid site the store's rules refuse. Nothing is refunded by itself, so a payment issue asks
/// them to refund the customer.
/// </summary>
public sealed class SiteAbandonTests
{
    private static readonly DateTime _now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<PaymentIssue> _issues = [];
    private readonly RecordingNotifier _notifier = new();
    private bool _recordsIssues = true;

    /// <summary>
    /// A refused site that was paid for at the checkout, or whose free trial the payment provider charges for when it ends,
    /// without the store being asked. The issue names no amount, which it can't know.
    /// </summary>
    [Theory]
    [InlineData(29, null)]
    [InlineData(0, "sub_1")]
    public async Task ARefusedSite_IsGivenUp_AndLeavesStaffTheRefund(int paid, string providerSubscriptionId)
    {
        // Arrange
        var job = CreateRefusedJob();
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", Status = SubscriptionStatus.Trialing, ProviderKey = "Stripe", ProviderSubscriptionId = providerSubscriptionId };
        var release = CreateRelease(job, subscriptions: new InMemorySubscriptionStore(subscription), attempts: new InMemoryPaymentAttemptStore(CreateAttempt("attempt-1", amount: paid)));

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.AbandonedWithIssue, result);
        Assert.Equal((TenantProvisioningStatus.Abandoned, null, null, null), (job.Status, job.ProtectedAdminPassword, job.WaitingForPersonSinceUtc, job.NextAttemptUtc));
        Assert.StartsWith("Staff gave up this site after it was refused", job.LastError);

        var issue = Assert.Single(_issues);

        Assert.Equal((PaymentIssueKinds.OrderNotDelivered, "CheckoutSession", "session-1"), (issue.Kind, issue.ReferenceType, issue.ReferenceId));
        Assert.Equal((null, null, null), (issue.Amount, issue.ProviderKey, issue.ProviderReference));
        Assert.Contains("'bluebird'", issue.Message);
        Assert.Contains("Unless 'Site provisioning' shows it as created by now", issue.Message);
        Assert.Contains("cancel the subscription", issue.Message);
        Assert.Equal("The prefix is reserved.", issue.Error);
    }

    /// <summary>
    /// A site that waits for the rest of its payment isn't paid for, but what was paid is the customer's: a deposit or a
    /// gift card at the checkout, part of its balance, or some installments of the plan that replaced the balance.
    /// </summary>
    [Theory]
    [InlineData("deposit")]
    [InlineData("gift card")]
    [InlineData("part of the balance")]
    [InlineData("installment")]
    [InlineData("part of an installment")]
    public async Task AWaitingSitePaidInPart_IsGivenUp_AndLeavesStaffTheRefund(string paidWith)
    {
        // Arrange
        var job = CreateWaitingJob();
        var hasPlan = paidWith.EndsWith("installment", StringComparison.Ordinal);
        var hasPart = paidWith == "part of the balance";
        var balance = CreateBalance(hasPlan ? TransactionStatus.Canceled : hasPart ? TransactionStatus.PartiallyPaid : TransactionStatus.Outstanding, paid: hasPart ? 10m : 0m);
        var plans = new InMemoryInstallmentPlanStore();

        if (hasPlan)
        {
            await plans.CreateAsync(new InstallmentPlan
            {
                SourceTransactionId = "balance",
                Status = InstallmentPlanStatus.Active,
                Payments =
                [
                    new InstallmentPlanPayment { Number = 1, TransactionId = "installment-1", Status = paidWith == "installment" ? InstallmentPaymentStatus.Paid : InstallmentPaymentStatus.Due },
                    new InstallmentPlanPayment { Number = 2, Status = InstallmentPaymentStatus.Scheduled },
                ],
            }, TestContext.Current.CancellationToken);
        }

        PaymentAttempt[] attempts = paidWith == "deposit"
            ? [CreateAttempt("promise", amount: 29m, provider: TestSoldSitePayments.PayLater), CreateAttempt("deposit", amount: 10m)]
            : [CreateAttempt("promise", amount: 29m, provider: TestSoldSitePayments.PayLater)];

        var release = CreateRelease(
            job,
            new FakeTransactionStore(balance, new Transaction { ItemId = "installment-1", AmountPaid = 10m, Status = TransactionStatus.PartiallyPaid }),
            plans,
            attempts: new InMemoryPaymentAttemptStore(attempts),
            redeemed: paidWith == "gift card" ? [new CheckoutTenderHold { SessionId = "session-1", Amount = 10m, Status = CheckoutTenderHoldStatus.Redeemed }] : []);
        var before = (balance.Status, balance.AmountPaid);

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.AbandonedWithIssue, result);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Equal("session-1", Assert.Single(_issues).ReferenceId);
        Assert.Equal(before, (balance.Status, balance.AmountPaid));
    }

    /// <summary>
    /// The balance of a site was replaced by an installment plan, and Installment Plans was turned off since. The payments of the
    /// plan still tell that this customer paid for the same thing. A balance that was only canceled leaves nothing to refund.
    /// </summary>
    [Theory]
    [InlineData("buyer-1", "plan-1", 10, true)]
    [InlineData("buyer-1", "plan-1", 0, false)]
    [InlineData("buyer-1", "another-plan", 10, false)]
    [InlineData("buyer-2", "plan-1", 10, false)]
    public async Task AnInstallment_IsAPayment_WhenInstallmentPlansIsOff(string payer, string paidFor, int amount, bool expected)
    {
        // Arrange
        var balance = CreateBalance(TransactionStatus.Canceled, paid: 0m);
        balance.OwnerId = "buyer-1";
        balance.ReferenceType = "Subscription";
        balance.ReferenceId = "plan-1";
        var installment = new Transaction
        {
            ItemId = "installment-1",
            OwnerId = payer,
            ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType,
            ReferenceId = "installment-plan-1",
            ParentReferenceType = "Subscription",
            ParentReferenceId = paidFor,
            AmountPaid = amount,
        };

        // Act
        var result = await TestSoldSitePayments.Create(new FakeTransactionStore(balance, installment)).HasAnyAsync("session-1", [], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, result);
    }

    /// <summary>
    /// Nobody paid anything, so there is nothing to refund: a promise to pay, a payment that failed or was replaced, another
    /// purchase, an account to be invoiced and a plan nobody has paid yet are no payments. A refused site is one of them when its plan is delivered
    /// before it is paid, and the store invoices its subscription.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASiteNobodyPaidFor_IsGivenUp_WithoutAnIssue(bool refused)
    {
        // Arrange
        var job = refused ? CreateRefusedJob() : CreateWaitingJob();
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", Status = SubscriptionStatus.Active, ProviderKey = TestSoldSitePayments.PayLater, ProviderSubscriptionId = "promise" };
        var plans = new InMemoryInstallmentPlanStore();
        await plans.CreateAsync(new InstallmentPlan
        {
            SourceTransactionId = "balance",
            Status = InstallmentPlanStatus.Active,
            Payments = [new InstallmentPlanPayment { Number = 1, Status = InstallmentPaymentStatus.Scheduled }],
        }, TestContext.Current.CancellationToken);
        var replaced = CreateAttempt("replaced", amount: 29m);
        replaced.IsSuperseded = true;
        var release = CreateRelease(
            job,
            new FakeTransactionStore(CreateBalance(TransactionStatus.Canceled, paid: 0m)),
            plans,
            new InMemorySubscriptionStore(subscription),
            attempts: new InMemoryPaymentAttemptStore(CreateAttempt("promise", amount: 29m, provider: TestSoldSitePayments.PayLater), CreateAttempt("failed", amount: 29m, state: PaymentAttemptState.Failed), replaced),
            redeemed:
            [
                new CheckoutTenderHold { SessionId = "session-1", ProviderKey = TestSoldSitePayments.OnAccount, Amount = 10m, Status = CheckoutTenderHoldStatus.Redeemed },
                new CheckoutTenderHold { SessionId = "session-2", Amount = 10m, Status = CheckoutTenderHoldStatus.Redeemed },
            ]);

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.Abandoned, result);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Empty(_issues);
    }

    /// <summary>
    /// The payment method the site was bought with was turned off since. A promise to pay left a balance that says nothing was
    /// paid. A payment left none.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASiteWhosePaymentMethodIsOff_LeavesStaffTheRefund_OnlyWhenItWasPaidFor(bool paid)
    {
        // Arrange
        var job = CreateRefusedJob();
        var attempt = CreateAttempt("attempt-1", amount: 29m, provider: TestSoldSitePayments.PayLater);
        attempt.ObligationId = CheckoutObligations.OneTime;
        var balance = CreateBalance(TransactionStatus.Outstanding, paid: 0m);
        var release = CreateRelease(
            job,
            paid ? new FakeTransactionStore() : new FakeTransactionStore(balance),
            attempts: new InMemoryPaymentAttemptStore(attempt),
            paymentMethodsAreOff: true);

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(paid ? SiteAbandonResult.AbandonedWithIssue : SiteAbandonResult.Abandoned, result);
    }

    /// <summary>
    /// A paid site isn't created any more once its subscription ended, whichever button staff press.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APaidWaitingSiteWhoseSubscriptionEnded_IsGivenUp_AndLeavesStaffTheRefund(bool abandons)
    {
        // Arrange
        var job = CreateWaitingJob();
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = SubscriptionStatus.Expired };
        var release = CreateRelease(job, transactions: new FakeTransactionStore(CreateBalance(TransactionStatus.Paid, paid: 29m)), subscriptions: new InMemorySubscriptionStore(subscription));

        // Act
        if (abandons)
        {
            await PressAbandonAsync(job, release);
        }
        else
        {
            Assert.IsType<RedirectToActionResult>(await CreateController(job, SubscriptionPermissions.ManageSubscriptions).ReleasePaid(job.ItemId, release, Mock.Of<ISession>(), NullLogger<TenantProvisioningAdminController>.Instance));
        }

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.StartsWith("The subscription this site was bought with ended", job.LastError);
        Assert.Equal((PaymentIssueKinds.OrderNotDelivered, "session-1"), (Assert.Single(_issues).Kind, _issues[0].ReferenceId));
        Assert.Contains("Nothing was refunded: refund its customer yourself.", TextOf(Assert.Single(_notifier.Entries)));
    }

    /// <summary>
    /// The refund would be forgotten, so the site isn't given up.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WhenThePaymentIssueCannotBeRecorded_TheJobStaysAsItWas(bool refused, bool abandons)
    {
        // Arrange
        var job = refused ? CreateRefusedJob() : CreateWaitingJob();
        var (status, error) = (job.Status, job.LastError);
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = SubscriptionStatus.Expired };
        _recordsIssues = false;
        var release = CreateRelease(job, attempts: new InMemoryPaymentAttemptStore(CreateAttempt("attempt-1", amount: 29m)), subscriptions: new InMemorySubscriptionStore(subscription));

        // Act
        if (abandons)
        {
            await PressAbandonAsync(job, release);
        }
        else
        {
            await CreateController(job, SubscriptionPermissions.ManageSubscriptions).ReleasePaid(job.ItemId, release, Mock.Of<ISession>(), NullLogger<TenantProvisioningAdminController>.Instance);
        }

        // Assert
        var entry = Assert.Single(_notifier.Entries);

        Assert.Equal((status, "protected", error), (job.Status, job.ProtectedAdminPassword, job.LastError));
        Assert.Equal(NotifyType.Error, entry.Type);
        Assert.Contains("refund could not be recorded", TextOf(entry));
    }

    /// <summary>
    /// Giving a site up leaves its subscription as it is, so its balance can still be paid, and the store goes on invoicing the
    /// subscription's next cycles. Those payments pay for nothing. One that went on the buyer's account can be for something else they bought too, so staff are asked to look. Another
    /// subscription bought at the same checkout goes on as usual.
    /// </summary>
    [Theory]
    [InlineData("month", "A payment arrived for the site 'bluebird', which staff had given up. Unless")]
    [InlineData("month:cycle-2", "A payment arrived for the site 'bluebird', which staff had given up. Unless")]
    [InlineData("account-terms", "A payment arrived for another part of the purchase")]
    [InlineData("year", null)]
    [InlineData("year:cycle-2", null)]
    public async Task APaymentAfterStaffGaveUpARefusedSite_IsRecordedAsAPaymentIssue(string obligation, string message)
    {
        // Arrange
        var job = CreateRefusedJob();
        job.SubscriptionId = "site";
        var release = CreateRelease(job, subscriptions: new InMemorySubscriptionStore(CreateSupport(), CreateSubscriptionOfSite(SubscriptionStatus.Active)));
        await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);
        Assert.Empty(_issues);
        var balance = CreateBalance(TransactionStatus.Paid, paid: 29m);
        balance.ObligationId = obligation;

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(balance, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);

        if (message is null)
        {
            Assert.Empty(_issues);

            return;
        }

        var issue = Assert.Single(_issues);

        Assert.StartsWith(message, issue.Message);
        Assert.Equal((29m, "balance"), (issue.Amount, issue.ReferenceId));
    }

    /// <summary>
    /// The customer pays the balance of something else they bought with the site in installments. Their payments carry no
    /// checkout, so what the plan replaced tells what they are for.
    /// </summary>
    [Theory]
    [InlineData("month", "A payment arrived for the site 'bluebird'")]
    [InlineData(CheckoutObligations.OneTime, "A payment arrived for another part of the purchase")]
    public async Task AnInstallmentAfterStaffGaveUpARefusedSite_IsForWhatItsPlanReplaced(string obligation, string message)
    {
        // Arrange
        var job = CreateRefusedJob();
        var replaced = CreateBalance(TransactionStatus.Canceled, paid: 0m);
        replaced.ObligationId = obligation;
        var plans = new InMemoryInstallmentPlanStore();
        await plans.CreateAsync(new InstallmentPlan { ItemId = "plan-1", SourceTransactionId = replaced.ItemId, Status = InstallmentPlanStatus.Active }, TestContext.Current.CancellationToken);
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", ObligationId = "month", Status = SubscriptionStatus.Active };
        var release = CreateRelease(job, new FakeTransactionStore(replaced), plans, new InMemorySubscriptionStore(subscription));
        await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);
        var installment = new Transaction { ItemId = "installment-1", ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType, ReferenceId = "plan-1", Currency = "USD", AmountPaid = 10m, Status = TransactionStatus.Paid };

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(installment, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        var issue = Assert.Single(_issues);

        Assert.StartsWith(message, issue.Message);
        Assert.Equal((10m, "installment-1"), (issue.Amount, issue.ReferenceId));
    }

    /// <summary>
    /// A site waits for its payment, and can't be paid for any more: its balance was canceled, or its subscription ended.
    /// Another subscription bought at the same checkout goes on, and doesn't hold the site's name for it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWaitingSite_IsGivenUpWithItsOwnSubscription_WhileAnotherOfItsCheckoutGoesOn(bool isCanceled)
    {
        // Arrange
        var job = CreateWaitingJob();
        job.SubscriptionId = "site";
        var ofSite = CreateBalance(isCanceled ? TransactionStatus.Canceled : TransactionStatus.Outstanding, paid: 0m);
        ofSite.ObligationId = "month";
        var ofSupport = CreateBalance(TransactionStatus.Outstanding, paid: 0m);
        ofSupport.ItemId = "support-balance";
        ofSupport.ObligationId = "year";
        var site = CreateSubscriptionOfSite(isCanceled ? SubscriptionStatus.Incomplete : SubscriptionStatus.Expired);
        var release = CreateRelease(job, new FakeTransactionStore(ofSite, ofSupport), subscriptions: new InMemorySubscriptionStore(CreateSupport(), site));

        // Act
        var isGivenUp = isCanceled
            ? await release.AbandonUnpayableAsync(ofSite, TestContext.Current.CancellationToken)
            : await release.AbandonEndedAsync(site, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(isGivenUp);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
    }

    /// <summary>
    /// Another subscription bought at the same checkout is paid, and the site's isn't. Giving the site up must not create it.
    /// </summary>
    [Fact]
    public async Task AWaitingSite_IsNotPaidForByAnotherSubscriptionOfItsCheckout()
    {
        // Arrange
        var job = CreateWaitingJob();
        job.SubscriptionId = "site";
        var paid = CreateBalance(TransactionStatus.Paid, paid: 29m);
        paid.ObligationId = "year";
        var release = CreateRelease(job, new FakeTransactionStore(paid), subscriptions: new InMemorySubscriptionStore(CreateSupport(), CreateSubscriptionOfSite(SubscriptionStatus.Incomplete)));

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.AbandonedWithIssue, result);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
    }

    /// <summary>
    /// A job recorded by an earlier build names the first subscription of its checkout, which can be another one than the site's.
    /// The payment of the site's own queues it all the same.
    /// </summary>
    [Fact]
    public async Task AWaitingSite_IsPaidForByItsOwnSubscription_WhicheverItsJobNames()
    {
        // Arrange
        var job = CreateWaitingJob();
        job.SubscriptionId = "support";
        var paid = CreateBalance(TransactionStatus.Paid, paid: 29m);
        paid.ObligationId = "month";
        var release = CreateRelease(job, new FakeTransactionStore(paid), subscriptions: new InMemorySubscriptionStore(CreateSupport(), CreateSubscriptionOfSite(SubscriptionStatus.Incomplete)));

        // Act
        var result = await release.ReleaseByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteReleaseResult.Queued, result);
        Assert.Equal(TenantProvisioningStatus.Pending, job.Status);
    }

    /// <summary>
    /// Staff found the payment of a site. The hourly check can take the job first, and the site is being created then.
    /// </summary>
    [Theory]
    [InlineData(TenantProvisioningStatus.Succeeded, "The payment was found and the site was created.")]
    [InlineData(TenantProvisioningStatus.Running, "The payment was found and the site is being created right now.")]
    [InlineData(TenantProvisioningStatus.Failed, "The payment was found, but the site was not created yet.")]
    public async Task FindingThePaymentOfASite_SaysWhatCameOfIt(TenantProvisioningStatus outcome, string expected)
    {
        // Arrange
        var job = CreateWaitingJob();
        var provisioning = new Mock<ITenantProvisioningService>();
        provisioning.Setup(service => service.ProvisionAsync(job.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(outcome);

        // Act
        await CreateController(job, SubscriptionPermissions.ManageSubscriptions, provisioning.Object).ReleasePaid(job.ItemId, CreateRelease(job, new FakeTransactionStore(CreateBalance(TransactionStatus.Paid, paid: 29m))), Mock.Of<ISession>(), NullLogger<TenantProvisioningAdminController>.Instance);

        // Assert
        Assert.StartsWith(expected, TextOf(Assert.Single(_notifier.Entries)));
    }

    /// <summary>
    /// Another subscription bought with the site is paid once the site's own is over, while its job still waits. The job is given
    /// up then, and what was paid for the site before is not forgotten.
    /// </summary>
    [Fact]
    public async Task APaymentThatEndsAWaitingJob_LeavesStaffWhatWasPaidBefore()
    {
        // Arrange
        var job = CreateWaitingJob();
        job.SubscriptionId = "site";
        var release = CreateRelease(
            job,
            new FakeTransactionStore(CreateBalance(TransactionStatus.Outstanding, paid: 0m)),
            subscriptions: new InMemorySubscriptionStore(CreateSupport(), CreateSubscriptionOfSite(SubscriptionStatus.Expired)),
            redeemed: [new CheckoutTenderHold { SessionId = "session-1", Amount = 10m, Status = CheckoutTenderHoldStatus.Redeemed }]);
        var support = CreateBalance(TransactionStatus.Paid, paid: 29m);
        support.ObligationId = "year";

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(support, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Equal(PaymentIssueKinds.OrderNotDelivered, Assert.Single(_issues).Kind);
    }

    /// <summary>
    /// A job recorded long ago can name no checkout. Nothing tells what was paid then, so staff are asked to look.
    /// </summary>
    [Fact]
    public async Task ARefusedJobWithoutACheckout_CanBeGivenUp()
    {
        // Arrange
        var job = CreateRefusedJob();
        job.CheckoutSessionId = null;

        // Act
        var result = await CreateRelease(job).AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.AbandonedWithIssue, result);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
    }

    /// <summary>
    /// A payment was refunded, and the bank took it back as well. Paid again after staff gave the site up, the balance shows as
    /// much refunded as paid. The payment is recorded all the same, and names no amount.
    /// </summary>
    [Fact]
    public async Task APaymentOfABalanceThatWasRefundedBefore_IsRecordedWithoutAnAmount()
    {
        // Arrange
        var job = CreateRefusedJob();
        var release = CreateRelease(job);
        await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);
        var balance = CreateBalance(TransactionStatus.Paid, paid: 29m);
        balance.AmountRefunded = 29m;

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(balance, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(Assert.Single(_issues).Amount);
    }

    /// <summary>
    /// The balance of a site that waits for the rest of its payment is canceled, or its subscription ends. The job is given up by
    /// itself, and leaves staff the refund. Nothing looks at such a job again, so it is given up also when that can't be recorded.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task APartlyPaidSiteThatIsGivenUpByItself_LeavesStaffTheRefund(bool hasEnded, bool isRecorded)
    {
        // Arrange
        var job = CreateWaitingJob();
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = hasEnded ? SubscriptionStatus.Expired : SubscriptionStatus.Incomplete };
        var balance = CreateBalance(TransactionStatus.Canceled, paid: 10m);
        _recordsIssues = isRecorded;
        var release = CreateRelease(job, new FakeTransactionStore(balance), subscriptions: new InMemorySubscriptionStore(subscription));

        // Act
        var isGivenUp = hasEnded
            ? await release.AbandonEndedAsync(subscription, TestContext.Current.CancellationToken)
            : await release.AbandonUnpayableAsync(balance, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(isGivenUp);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Equal(PaymentIssueKinds.OrderNotDelivered, Assert.Single(_issues).Kind);
    }

    /// <summary>
    /// The subscription of a refused site ends. The next hourly check gives the job up. It can hold the job at this moment, and a
    /// conflict would undo the end of the subscription too.
    /// </summary>
    [Fact]
    public async Task ARefusedSiteWhoseSubscriptionEnds_IsLeftToItsHourlyCheck()
    {
        // Arrange
        var job = CreateRefusedJob();
        var subscription = new Subscription { ItemId = "sub-1", CheckoutSessionId = "session-1", Status = SubscriptionStatus.Expired };

        // Act
        var isGivenUp = await CreateRelease(job, subscriptions: new InMemorySubscriptionStore(subscription)).AbandonEndedAsync(subscription, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(isGivenUp);
        Assert.True(job.IsWaitingForPerson);
    }

    /// <summary>
    /// Staff gave a site up, and then waived what its customer still owed, which settles the balance. Nobody paid it then. A part
    /// that had been paid can be paid since the site was given up, so staff are asked to look.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task ABalanceThatIsWaivedAfterStaffGaveTheSiteUp_IsNoPayment(int paidBefore)
    {
        // Arrange
        var job = CreateRefusedJob();
        var release = CreateRelease(job);
        await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);
        var balance = CreateBalance(TransactionStatus.Paid, paidBefore);
        balance.AmountAdjusted = 29m - paidBefore;
        balance.SettlementMethod = TransactionsConstants.SettlementMethods.Adjusted;

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(balance, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        if (paidBefore == 0)
        {
            Assert.Empty(_issues);
        }
        else
        {
            Assert.EndsWith("If that was for the site, refund it, unless you did already.", Assert.Single(_issues).Message);
        }
    }

    /// <summary>
    /// The site exists, its customer paid a part, and staff waived the rest. No payment arrived, and the site is theirs, so nothing
    /// is to be refunded.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Expired)]
    public async Task ABalanceThatIsWaivedForASiteThatExists_AsksForNoRefund(SubscriptionStatus status)
    {
        // Arrange
        var job = CreateRefusedJob();
        TenantProvisioningPaymentRelease.MarkSubscriptionEnded(job, _now, siteExists: true);
        var release = CreateRelease(job, subscriptions: new InMemorySubscriptionStore(CreateSubscriptionOfSite(status)));
        var balance = CreateBalance(TransactionStatus.Paid, paid: 10m);
        balance.ObligationId = "month";
        balance.AmountAdjusted = 19m;
        balance.SettlementMethod = TransactionsConstants.SettlementMethods.Adjusted;

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(balance, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_issues);
    }

    [Theory]
    [InlineData(TenantProvisioningStatus.Pending)]
    [InlineData(TenantProvisioningStatus.Running)]
    [InlineData(TenantProvisioningStatus.Failed)]
    [InlineData(TenantProvisioningStatus.Succeeded)]
    [InlineData(TenantProvisioningStatus.Abandoned)]
    public async Task AJobThatWaitsForNobody_CannotBeGivenUp(TenantProvisioningStatus status)
    {
        // Arrange
        var job = CreateRefusedJob();
        job.Status = status;

        if (status == TenantProvisioningStatus.Failed)
        {
            job.EndWait();
        }

        // Act
        await PressAbandonAsync(job, CreateRelease(job));

        // Assert
        Assert.Equal((status, "The prefix is reserved."), (job.Status, job.LastError));
        Assert.Equal(SiteAbandonResult.NotAllowed, await CreateRelease(job).AbandonByStaffAsync(job, TestContext.Current.CancellationToken));
        Assert.Contains("can be abandoned", TextOf(Assert.Single(_notifier.Entries)));
    }

    /// <summary>
    /// What staff are told after they press 'Abandon site'.
    /// </summary>
    [Theory]
    [InlineData(true, 29, NotifyType.Warning, "The site was abandoned. Nothing was refunded:")]
    [InlineData(true, 0, NotifyType.Success, "The site was abandoned. If it was sold")]
    [InlineData(false, 29, NotifyType.Warning, "The site was not abandoned, because it is paid for.")]
    [InlineData(false, 0, NotifyType.Success, "The site was abandoned.")]
    public async Task Abandon_TellsStaffWhatCameOfIt(bool refused, int paid, NotifyType type, string message)
    {
        // Arrange
        var job = refused ? CreateRefusedJob() : CreateWaitingJob();
        var release = CreateRelease(job, transactions: new FakeTransactionStore(CreateBalance(paid > 0 ? TransactionStatus.Paid : TransactionStatus.Outstanding, paid)));

        // Act
        await PressAbandonAsync(job, release);

        // Assert
        var entry = Assert.Single(_notifier.Entries);

        Assert.Equal(type, entry.Type);
        Assert.StartsWith(message, TextOf(entry));
        Assert.Equal(!refused && paid > 0 ? TenantProvisioningStatus.Pending : TenantProvisioningStatus.Abandoned, job.Status);
    }

    [Fact]
    public async Task Abandon_WithoutThePermission_ChangesNothing()
    {
        // Arrange
        var job = CreateRefusedJob();
        var controller = CreateController(job, SubscriptionPermissions.ManageOwnSubscriptions);

        // Act
        var result = await controller.Abandon(job.ItemId, CreateRelease(job), Mock.Of<ISession>(), NullLogger<TenantProvisioningAdminController>.Instance);

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.True(job.IsWaitingForPerson);
        Assert.Empty(_notifier.Entries);
    }

    private static string TextOf(NotifyEntry entry)
        => Assert.IsType<LocalizedHtmlString>(entry.Message).Value;

    private async Task PressAbandonAsync(TenantProvisioningJob job, TenantProvisioningPaymentRelease release)
        => Assert.IsType<RedirectToActionResult>(await CreateController(job, SubscriptionPermissions.ManageSubscriptions).Abandon(job.ItemId, release, Mock.Of<ISession>(), NullLogger<TenantProvisioningAdminController>.Instance));

    private TenantProvisioningAdminController CreateController(TenantProvisioningJob job, global::OrchardCore.Security.Permissions.Permission permission, ITenantProvisioningService provisioning = null)
        => new(
            new InMemoryTenantProvisioningJobStore(job),
            provisioning ?? new Mock<ITenantProvisioningService>(MockBehavior.Strict).Object,
            TestSecurity.Granting(permission),
            _notifier,
            new EchoHtmlLocalizer<TenantProvisioningAdminController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = TestSecurity.User("operator") },
            },
        };

    private TenantProvisioningPaymentRelease CreateRelease(
        TenantProvisioningJob job,
        FakeTransactionStore transactions = null,
        InMemoryInstallmentPlanStore plans = null,
        InMemorySubscriptionStore subscriptions = null,
        InMemoryPaymentAttemptStore attempts = null,
        CheckoutTenderHold[] redeemed = null,
        bool paymentMethodsAreOff = false)
    {
        transactions ??= new FakeTransactionStore();
        plans ??= new InMemoryInstallmentPlanStore();

        var issues = new Mock<IPaymentIssueRecorder>();
        issues
            .Setup(recorder => recorder.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(() => _recordsIssues);

        return new TenantProvisioningPaymentRelease(
            new InMemoryTenantProvisioningJobStore(job),
            [transactions],
            new SubscriptionManager(subscriptions ?? new InMemorySubscriptionStore(), [], NullLogger<CatalogManager<Subscription>>.Instance),
            [plans],
            issues.Object,
            TestSoldSitePayments.Create(transactions, plans, attempts, redeemed, paymentMethodsAreOff),
            Mock.Of<IShellHost>(),
            new TestClock(_now));
    }

    private static TenantProvisioningJob CreateRefusedJob()
        => new()
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "bluebird",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.Failed,
            LastError = "The prefix is reserved.",
            NextAttemptUtc = _now.AddMinutes(20),
            WaitingForPersonSinceUtc = _now.AddHours(-5),
            IsWaitAnnounced = true,
        };

    private static TenantProvisioningJob CreateWaitingJob()
        => new()
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "bluebird",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.AwaitingPayment,
        };

    // The checkout was for the site's plan, and started one subscription for each billing interval.
    private static Subscription CreateSubscriptionOfSite(SubscriptionStatus status)
        => new() { ItemId = "site", CheckoutSessionId = "session-1", ObligationId = "month", ReferenceVersionId = "plan-v1", Status = status, Lines = [new SubscriptionLine { ItemId = "plan-v1" }] };

    private static Subscription CreateSupport()
        => new() { ItemId = "support", CheckoutSessionId = "session-1", ObligationId = "year", ReferenceVersionId = "plan-v1", Status = SubscriptionStatus.Active, Lines = [new SubscriptionLine { ItemId = "support-line" }] };

    private static Transaction CreateBalance(TransactionStatus status, decimal paid)
        => new()
        {
            ItemId = "balance",
            CheckoutSessionId = "session-1",
            ObligationId = CheckoutObligations.OneTime,
            Currency = "USD",
            Amount = 29m,
            TotalAmount = 29m,
            AmountPaid = paid,
            Status = status,
        };

    private static PaymentAttempt CreateAttempt(string id, decimal amount, PaymentAttemptState state = PaymentAttemptState.Succeeded, string provider = "Stripe")
        => new()
        {
            ItemId = id,
            SessionId = "session-1",
            ProviderKey = provider,
            Currency = "USD",
            ConfirmedAmount = amount,
            State = state,
        };
}
