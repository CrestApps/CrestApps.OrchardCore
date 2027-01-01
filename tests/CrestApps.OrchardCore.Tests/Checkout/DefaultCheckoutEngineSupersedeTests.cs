using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using Xunit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// A payment begun for one total and set aside for another: by an edit (the release service) or by the next begin when
/// the total changed without one. The provider here answers like Stripe: a key it has seen with other parameters is
/// refused, and a payment it was told to cancel is canceled.
/// </summary>
public sealed class DefaultCheckoutEngineSupersedeTests
{
    private const string ProviderKey = "card";

    /// <summary>
    /// M2 (final review): an edit that leaves the total unchanged cancels and supersedes the payment, and the next attempt
    /// got the same idempotency key (only failed attempts counted in the suffix) with its own attempt id in the metadata.
    /// Stripe refuses a key reused with different parameters, so the buyer could not pay until the total changed.
    /// </summary>
    [Fact]
    public async Task AfterAnEditThatKeepsTheTotal_TheNextPaymentGetsItsOwnIdempotencyKey()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, release) = Create(attempts, provider);
        sessions.Seed(CreateSession(25m));

        Assert.True((await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken)).Succeeded);
        Assert.Equal(CheckoutPaymentReleaseResult.Released, await release.ReleaseAsync("session-1", TestContext.Current.CancellationToken));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded, outcome.ProviderErrorMessage);

        var keys = (await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).Select(attempt => attempt.IdempotencyKey).ToArray();

        Assert.Equal(2, keys.Length);
        Assert.Equal(2, keys.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    /// M1 (final review): when the total changed without the release, the next begin set the old payment aside only
    /// locally. Its client secret stayed live at the provider, and declines against it named a superseded attempt, so
    /// nothing counted them. It is now canceled at the provider first.
    /// </summary>
    [Fact]
    public async Task WhenTheTotalChangedWithoutARelease_TheOldPaymentIsCanceledAtTheProvider()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, _) = Create(attempts, provider);
        var session = CreateSession(25m);
        sessions.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var first = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));

        SetTotal(session, 30m);

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded, outcome.ProviderErrorMessage);
        Assert.Equal([first.ItemId], provider.CanceledAttemptIds);
        Assert.True(first.IsSuperseded);
    }

    /// <summary>
    /// M1 (final review): a payment for the old total that the provider won't cancel is not set aside, and no second payment
    /// is begun next to it.
    /// </summary>
    [Fact]
    public async Task WhenTheOldPaymentCantBeCanceled_NoSecondPaymentIsBegun()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, _) = Create(attempts, provider);
        var session = CreateSession(25m);
        sessions.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        SetTotal(session, 30m);
        provider.CancelSucceeds = false;

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.NotNull(outcome.ProviderErrorMessage);
        Assert.Equal(1, provider.BeginCalls);

        var attempt = Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        Assert.False(attempt.IsSuperseded);
    }

    /// <summary>
    /// Round 4: the buyer's payment for the old total succeeds between the verify and the cancel. Stripe's plain cancel
    /// refunds a succeeded PaymentIntent, so the payment the buyer just made was refunded and set aside. The cancel now never
    /// refunds: the payment stands, and no second payment is begun.
    /// </summary>
    [Fact]
    public async Task WhenTheOldPaymentSucceedsDuringItsCancel_ItStands_AndIsNeverRefunded()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, _) = Create(attempts, provider);
        var session = CreateSession(25m);
        sessions.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        SetTotal(session, 30m);
        provider.PaidDuringCancel = true;

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Empty(provider.RefundedAttemptIds);
        Assert.Equal(1, provider.BeginCalls);
        Assert.False(Assert.Single(await attempts.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).IsSuperseded);
    }

    /// <summary>
    /// Round 4: expiring a checkout cancels its open payments. One the buyer paid since the last check is never refunded to
    /// expire the checkout: the refusal keeps the checkout open, for the sweep to complete.
    /// </summary>
    [Fact]
    public async Task ExpiringACheckout_WhosePaymentSucceedsDuringItsCancel_NeverRefundsIt_AndKeepsItOpen()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, _) = Create(attempts, provider);
        var session = CreateSession(25m);
        sessions.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        session.Status = CheckoutSessionStatus.PaymentPending;
        provider.PaidDuringCancel = true;

        var result = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Pending, result.Status);
        Assert.Empty(provider.RefundedAttemptIds);
        Assert.Equal(CheckoutSessionStatus.PaymentPending, session.Status);
    }

    /// <summary>
    /// Round 4: a checkout waiting on a payment whose provider was turned off can never get an answer or a cancel, so it was
    /// kept open on every sweep, holding its stock, coupon and tender for good. It now expires, and the payment is put in
    /// front of staff to check at the gateway. A provider turned off only for a moment comes back, so the payment is waited
    /// on for a day first (review of round 4).
    /// </summary>
    /// <remarks>
    /// The day is counted from when the provider was first found missing, not from when the payment was begun, so an older
    /// payment, such as a bank debit still processing, isn't expired by a sweep that runs while the provider is briefly off
    /// (second review of round 4).
    /// </remarks>
    [Fact]
    public async Task ExpiringACheckout_WhosePaymentsProviderIsGone_ExpiresIt_AndRecordsThePaymentForReview()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var issues = new List<PaymentIssue>();
        var clock = new TestClock(DateTime.UtcNow);
        var (engine, sessions, _) = Create(attempts, new StripeLikeProvider(), issues, clock);
        var session = CreateSession(25m);
        session.Status = CheckoutSessionStatus.PaymentPending;
        sessions.Seed(session);

        await attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-gone",
            SessionId = "session-1",
            ProviderKey = "turned-off",
            ObligationId = CheckoutObligations.OneTime,
            ProviderReference = "pi_gone",
            ExpectedAmount = 25m,
            Currency = "USD",
            State = PaymentAttemptState.Pending,
            CreatedUtc = clock.UtcNow.AddDays(-3),
        }, TestContext.Current.CancellationToken);

        var firstSweep = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        clock.UtcNow = clock.UtcNow.AddHours(23);
        var withinTheDay = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Pending, firstSweep.Status);
        Assert.Equal(CheckoutCompletionStatus.Pending, withinTheDay.Status);
        Assert.Empty(issues);

        clock.UtcNow = clock.UtcNow.AddHours(2);
        var result = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);
        Assert.Equal(CheckoutSessionStatus.Expired, session.Status);

        var issue = Assert.Single(issues);
        Assert.Equal(PaymentIssueKinds.PaymentNotConfirmed, issue.Kind);
        Assert.Equal("pi_gone", issue.ProviderReference);
        Assert.Equal(25m, issue.Amount);
    }

    /// <summary>
    /// Review of round 4: a payment that never reached its provider has nothing to check at the gateway, so its expired
    /// checkout records no payment issue.
    /// </summary>
    [Fact]
    public async Task ExpiringACheckout_WhosePaymentNeverReachedItsGoneProvider_RecordsNoIssue()
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var issues = new List<PaymentIssue>();
        var (engine, sessions, _) = Create(attempts, new StripeLikeProvider(), issues);
        var session = CreateSession(25m);
        session.Status = CheckoutSessionStatus.PaymentPending;
        sessions.Seed(session);

        await attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-unsent",
            SessionId = "session-1",
            ProviderKey = "turned-off",
            ObligationId = CheckoutObligations.OneTime,
            ExpectedAmount = 25m,
            Currency = "USD",
            State = PaymentAttemptState.Created,
            CreatedUtc = DateTime.UtcNow.AddDays(-2),
        }, TestContext.Current.CancellationToken);

        var result = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);
        Assert.Empty(issues);
    }

    /// <summary>
    /// Round 4: a payment whose cancel keeps failing kept its checkout open for good. A checkout waits on it for a bounded
    /// time; within it the checkout stays open, and after it the checkout expires and the payment is recorded for review.
    /// </summary>
    [Theory]
    [InlineData(29, false)]
    [InlineData(31, true)]
    public async Task ExpiringACheckout_WhosePaymentWontCancel_WaitsOnlySoLong(int daysWaited, bool expires)
    {
        var attempts = new InMemoryPaymentAttemptStore();
        var issues = new List<PaymentIssue>();
        var provider = new StripeLikeProvider { CancelSucceeds = false };
        var (engine, sessions, _) = Create(attempts, provider, issues);
        var session = CreateSession(25m);
        session.Status = CheckoutSessionStatus.PaymentPending;
        sessions.Seed(session);

        await attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-stuck",
            SessionId = "session-1",
            ProviderKey = ProviderKey,
            ObligationId = CheckoutObligations.OneTime,
            ProviderReference = "pi_stuck",
            ExpectedAmount = 25m,
            Currency = "USD",
            State = PaymentAttemptState.Pending,
            CreatedUtc = DateTime.UtcNow.AddDays(-daysWaited),
        }, TestContext.Current.CancellationToken);

        var result = await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(expires ? CheckoutCompletionStatus.Canceled : CheckoutCompletionStatus.Pending, result.Status);
        Assert.Equal(expires ? CheckoutSessionStatus.Expired : CheckoutSessionStatus.PaymentPending, session.Status);
        Assert.Equal(expires ? 1 : 0, issues.Count(issue => issue.Kind == PaymentIssueKinds.PaymentNotConfirmed));
    }

    /// <summary>
    /// Issue 1798, item 8: paying another way was refused with "finish the other payment, or try again in a few minutes"
    /// when the other payment's method had been turned off: nothing could finish it. It is still refused while that payment
    /// may take the money, with the true reason, which is what the buyer is told.
    /// </summary>
    [Fact]
    public async Task PayingAnotherWay_WhileThePaymentsProviderIsGone_IsRefusedWithTheTrueReason()
    {
        // Arrange
        var attempts = new InMemoryPaymentAttemptStore();
        var provider = new StripeLikeProvider();
        var (engine, sessions, _) = Create(attempts, provider);
        sessions.Seed(CreateSession(25m));
        await attempts.CreateAsync(GoneAttempt("pi_gone", DateTime.UtcNow.AddMinutes(-10)), TestContext.Current.CancellationToken);

        // Act
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(outcome.Succeeded);
        Assert.Equal(0, provider.BeginCalls);
        Assert.Contains("isn't available right now", outcome.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("isn't available right now", outcome.ProviderErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("choose another payment method", outcome.ErrorMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// Issue 1798, item 8: one that never reached its provider holds nothing there, so the buyer pays another way. For the
    /// first minutes it may be a begin whose answer is still on its way, so it is left alone.
    /// </summary>
    [Theory]
    [InlineData(10, true)]
    [InlineData(1, false)]
    public async Task PayingAnotherWay_WhenThePaymentNeverReachedItsGoneProvider_Works(int minutesAgo, bool begins)
    {
        // Arrange
        var attempts = new InMemoryPaymentAttemptStore();
        var (engine, sessions, _) = Create(attempts, new StripeLikeProvider());
        sessions.Seed(CreateSession(25m));

        var unsent = GoneAttempt(reference: null, DateTime.UtcNow.AddMinutes(-minutesAgo));
        await attempts.CreateAsync(unsent, TestContext.Current.CancellationToken);

        // Act
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(begins, outcome.Succeeded);
        Assert.Equal(begins, unsent.IsSuperseded);
    }

    private static PaymentAttempt GoneAttempt(string reference, DateTime createdUtc)
        => new()
        {
            ItemId = "attempt-gone",
            SessionId = "session-1",
            ProviderKey = "turned-off",
            ObligationId = CheckoutObligations.OneTime,
            ProviderReference = reference,
            ExpectedAmount = 25m,
            Currency = "USD",
            State = reference is null ? PaymentAttemptState.Created : PaymentAttemptState.Pending,
            CreatedUtc = createdUtc,
        };

    private static void SetTotal(CheckoutSession session, decimal total)
    {
        var invoice = session.GetOrCreate<CheckoutInvoice>();
        invoice.InitialPaymentAmount = total;
        invoice.DueNow = total;
        invoice.GrandTotal = total;
        invoice.LineItems = [new CheckoutLineItem { ItemId = "tx-1", Quantity = 1, UnitPrice = total }];
        session.Put(invoice);
    }

    private static CheckoutSession CreateSession(decimal total)
    {
        var session = new CheckoutSession
        {
            SessionId = "session-1",
            Status = CheckoutSessionStatus.Pending,
            Currency = "USD",
        };

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = CheckoutConstants.PaymentStepKey,
            Order = int.MaxValue,
        });

        session.Put(new CheckoutInvoice { Currency = "USD" });
        SetTotal(session, total);

        return session;
    }

    private static (DefaultCheckoutEngine Engine, InMemoryCheckoutSessionStore Sessions, CheckoutPaymentReleaseService Release) Create(InMemoryPaymentAttemptStore attempts, StripeLikeProvider provider, List<PaymentIssue> issues = null, TestClock clock = null)
    {
        var issueRecorder = new Mock<CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();
        issueRecorder
            .Setup(recorder => recorder.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => issues?.Add(issue))
            .ReturnsAsync(true);

        var sessions = new InMemoryCheckoutSessionStore();

        var providerResolver = new Mock<ICheckoutPaymentProviderResolver>();
        providerResolver.Setup(resolver => resolver.GetProvider(ProviderKey)).Returns(provider);

        var distributedLock = new Mock<IDistributedLock>();
        distributedLock
            .Setup(@lock => @lock.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((new NoopLocker(), true));

        var engine = new DefaultCheckoutEngine(
            sessions,
            attempts,
            providerResolver.Object,
            Mock.Of<ICheckoutRecurringPaymentProviderResolver>(),
            new CheckoutReconciliationService(attempts, providerResolver.Object, clock ?? new TestClock(DateTime.UtcNow), NullLogger<CheckoutReconciliationService>.Instance),
            Mock.Of<ICheckoutRefundService>(),
            [],
            distributedLock.Object,
            new Mock<ISession>().Object,
            clock ?? new TestClock(DateTime.UtcNow),
            NullLogger<DefaultCheckoutEngine>.Instance,
            paymentRecorders: new CheckoutPaymentRecorders(issueRecorder.Object));

        var release = new CheckoutPaymentReleaseService(sessions, attempts, providerResolver.Object, distributedLock.Object, new Mock<ISession>().Object, clock ?? new TestClock(DateTime.UtcNow), NullLogger<CheckoutPaymentReleaseService>.Instance);

        return (engine, sessions, release);
    }

    // Answers like Stripe: a PaymentIntent per idempotency key, and the same key with other parameters (here, another
    // attempt id in the metadata) refused.
    private sealed class StripeLikeProvider : ICheckoutPaymentProvider
    {
        private readonly Dictionary<string, string> _attemptByKey = new(StringComparer.Ordinal);

        public bool CancelSucceeds { get; set; } = true;

        // The buyer's confirm succeeds just before the cancel: a cancel that may refund refunds it, as Stripe's plain cancel
        // does, and one that never refunds is refused.
        public bool PaidDuringCancel { get; set; }

        public List<string> RefundedAttemptIds { get; } = [];

        public int BeginCalls { get; private set; }

        public List<string> CanceledAttemptIds { get; } = [];

        public string Key => ProviderKey;

        public string DisplayName => ProviderKey;

        public PaymentProviderCapabilities Capabilities { get; } = new() { SupportsOneTimePayments = true, IsCardNotPresent = true };

        public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
        {
            BeginCalls++;

            if (_attemptByKey.TryGetValue(context.Attempt.IdempotencyKey, out var attemptId) && attemptId != context.Attempt.ItemId)
            {
                return Task.FromResult(PaymentBeginResult.Failure("Keys for idempotent requests can only be used with the same parameters they were first used with."));
            }

            _attemptByKey[context.Attempt.IdempotencyKey] = context.Attempt.ItemId;

            return Task.FromResult(PaymentBeginResult.Success("pi_" + context.Attempt.ItemId));
        }

        public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(new PaymentVerificationResult { Status = PaymentStatus.Unknown });

        public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        {
            if (!CancelSucceeds)
            {
                return Task.FromResult(PaymentCancelResult.Failure("The PaymentIntent is processing."));
            }

            if (PaidDuringCancel)
            {
                if (context.VoidOnly)
                {
                    return Task.FromResult(PaymentCancelResult.Failure("The PaymentIntent succeeded."));
                }

                RefundedAttemptIds.Add(context.Attempt.ItemId);
            }

            CanceledAttemptIds.Add(context.Attempt.ItemId);

            return Task.FromResult(PaymentCancelResult.Success());
        }
    }

    private sealed class NoopLocker : ILocker
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public void Dispose()
        {
        }
    }
}
