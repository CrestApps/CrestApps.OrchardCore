using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using Xunit;
using ISession = YesSql.ISession;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The engine is the only component allowed to move money, so these tests are about ordering and refusal:
/// a durable record exists before any provider is contacted, a checkout is never completed on anything but
/// the provider's own confirmation, and money already taken is returned when the purchase cannot complete.
/// </summary>
public sealed class DefaultCheckoutEngineTests
{
    private const string ProviderKey = "test-provider";
    private const string Currency = "USD";

    /// <summary>
    /// The single most important ordering guarantee: if the process dies between creating the attempt and
    /// hearing back from the gateway, the attempt is what lets the reconciliation sweep find the charge.
    /// Contacting the gateway first would make that charge invisible.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_PersistsTheAttemptBeforeCallingTheProvider()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var attemptsAtProviderCall = -1;

        var provider = new RecordingProvider(ProviderKey)
        {
            OnBegin = async () => attemptsAtProviderCall = (await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).Count(),
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, attemptsAtProviderCall);
    }

    [Fact]
    public async Task BeginPaymentAsync_WithTheCallersIdempotencyKey_DerivesTheAttemptsKeyFromIt()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey));

        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        // Act
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey, IdempotencyKey = "booking_balance_b1_1" }, TestContext.Current.CancellationToken);

        // Assert
        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));

        Assert.StartsWith("booking_balance_b1_1_", attempt.IdempotencyKey, StringComparison.Ordinal);
    }

    /// <summary>
    /// The provider's reference is the only way to find the remote resource again. Storing it immediately is
    /// what stops a later failure in the same checkout from orphaning a real charge.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_StoresTheProviderReferenceOnTheAttempt()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey));
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));

        Assert.Equal("provider-ref", attempt.ProviderReference);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
        Assert.Equal(CheckoutObligations.OneTime, attempt.ObligationId);
    }

    /// <summary>
    /// A customer who refreshes the payment page or double-submits must not be charged twice, so beginning
    /// again resumes the existing attempts instead of creating a second set.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_ResumesExistingAttemptsInsteadOfCreatingDuplicates()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// An invoice with an up-front amount and a recurring interval owes two distinct obligations, and each
    /// gets its own attempt so a partial failure is attributable and can be compensated.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_CreatesOneAttemptPerObligation()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey));
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m, recurringAmount: 10m));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal(2, outcome.Steps.Count);

        var attempts = await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(2, attempts.Count());
        Assert.Contains(attempts, attempt => attempt.ObligationId == CheckoutObligations.OneTime);
    }

    /// <summary>
    /// Discovering that a provider cannot express the invoice <em>after</em> charging the customer would mean
    /// refunding them for a configuration mistake, so the capability check happens before any money moves.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_RefusesAProviderThatCannotSetUpRecurringPayments()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();

        var provider = new RecordingProvider(ProviderKey)
        {
            Capabilities = new PaymentProviderCapabilities
            {
                SupportsOneTimePayments = true,
                SupportsRecurringPayments = false,
            },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 0m, recurringAmount: 10m));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Empty(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        Assert.Equal(0, provider.BeginCallCount);
    }

    /// <summary>
    /// A recurring obligation must establish a billing agreement, not take one charge. Routing it down the
    /// one-time path would charge the customer once and then silently never bill them again.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_RoutesARecurringObligationToTheRecurringCapability()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 0m, recurringAmount: 10m));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions
        {
            ProviderKey = ProviderKey,
            ProviderData = new Dictionary<string, string> { ["paymentMethodId"] = "pm_123" },
        }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, provider.BeginRecurringCallCount);
        Assert.Equal(0, provider.BeginCallCount);

        var context = provider.LastRecurringContext;

        Assert.Equal(DurationType.Month, context.Interval.Type);
        Assert.Equal(1, context.Interval.Duration);
        Assert.Equal("recurring", Assert.Single(context.LineItems).ItemId);
        Assert.Equal("pm_123", context.ProviderData["paymentMethodId"]);
    }

    /// <summary>
    /// A provider whose declared capabilities promise recurring support but which ships no recurring
    /// implementation is a wiring mistake. Failing here is far better than taking a single charge for
    /// something the customer expects to renew.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_WhenNoRecurringImplementationIsRegistered_Fails()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, supportsRecurring: false);
        sessionStore.Seed(CreateSession(oneTimeAmount: 0m, recurringAmount: 10m));

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(0, provider.BeginCallCount);
    }

    [Fact]
    public async Task TryCompleteAsync_WhenProviderConfirms_CompletesAndRunsHandlers()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Completed, result.Status);
        Assert.True(result.IsCompleted);
        Assert.Equal(1, handler.CompletingCount);
        Assert.Equal(1, handler.CompletedCount);

        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutSessionStatus.Completed, session.Status);
        Assert.NotNull(session.CompletedUtc);
    }

    /// <summary>
    /// Completion is driven from the browser, a webhook, and a background sweep at once. Fulfillment running
    /// twice would double-provision whatever was bought, so the transition guards it.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_IsIdempotent_AndRunsFulfillmentOnlyOnce()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var first = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);
        var second = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Completed, first.Status);
        Assert.Equal(CheckoutCompletionStatus.AlreadyCompleted, second.Status);
        Assert.True(second.IsCompleted);
        Assert.Equal(1, handler.CompletedCount);
    }

    /// <summary>
    /// The browser polling, a provider webhook, and the reconciliation sweep can all try to finish the same
    /// checkout in the same instant. Exactly one of them may fulfill it: two would double-provision whatever
    /// the customer bought, and none would leave a paid checkout unfulfilled.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_CalledConcurrently_FulfillsExactlyOnce()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var results = await Task.WhenAll(Enumerable
            .Range(0, 8)
            .Select(_ => engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken)));

        Assert.All(results, result => Assert.True(result.IsCompleted));
        Assert.Single(results, result => result.Status == CheckoutCompletionStatus.Completed);
        Assert.Equal(1, handler.CompletedCount);
    }

    /// <summary>
    /// Beginning the same payment twice must reuse the attempt rather than create a second one, because a
    /// second attempt is a second charge for the same obligation.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_CalledTwice_ReusesTheSameAttempt()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var attempts = await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Single(attempts);
    }

    /// <summary>
    /// A provider that has not answered yet is not a failure. Reporting it as pending is what lets the client
    /// poll and the sweep retry, instead of a customer being told their successful payment failed.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenProviderHasNotConfirmed_ReportsPendingAndDoesNotFulfill()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();

        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Unknown },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Pending, result.Status);
        Assert.Contains(CheckoutObligations.OneTime, result.OutstandingObligationIds);
        Assert.Equal(0, handler.CompletedCount);

        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutSessionStatus.PaymentPending, session.Status);
    }

    /// <summary>
    /// The sweep asks the provider about a checkout waiting on its payment on every run. Each run must not make the
    /// checkout look fresh, or an abandoned 3-D Secure checkout never becomes old enough to expire.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenStillWaitingOnTheProvider_KeepsTheTimeItStartedWaiting()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var clock = new TestClock(DateTime.UtcNow);

        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Unknown },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider, clock: clock);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        var startedWaitingUtc = (await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).ModifiedUtc;

        // Act
        clock.UtcNow = clock.UtcNow.AddMinutes(30);
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutSessionStatus.PaymentPending, session.Status);
        Assert.Equal(startedWaitingUtc, session.ModifiedUtc);
    }

    [Fact]
    public async Task TryCompleteAsync_WhenProviderReportsFailure_FailsAndDoesNotFulfill()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();

        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Failed, TransactionId = "txn-failed" },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        Assert.Equal(0, handler.CompletedCount);
        Assert.True(handler.FailedCalled);

        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutSessionStatus.Failed, session.Status);
    }

    /// <summary>
    /// A failed handler may change the session, for example to stop naming an account it deleted as the owner. The
    /// session was committed before the handlers ran, so the engine saves it again afterwards.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenProviderReportsFailure_SavesTheSessionAfterTheFailedHandlers()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();

        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Failed, TransactionId = "txn-failed" },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        var savesBeforeHandler = -1;
        handler.OnFailed = _ => savesBeforeHandler = sessionStore.SaveCount;

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Act
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(savesBeforeHandler >= 0);
        Assert.True(sessionStore.SaveCount > savesBeforeHandler);
    }

    /// <summary>
    /// A refund that fails while undoing a checkout must be done by hand, so an operator sees it as a payment issue,
    /// not only in the log.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenTheCompensatingRefundFails_RecordsAPaymentIssue()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = context => context.Attempt.ObligationId == CheckoutObligations.OneTime
                ? new PaymentVerificationResult
                {
                    Status = PaymentStatus.Succeeded,
                    TransactionId = "txn-onetime",
                    ReportsAuthoritativeAmount = true,
                    Amount = context.Attempt.ExpectedAmount,
                    Currency = Currency,
                }
                : new PaymentVerificationResult { Status = PaymentStatus.Failed, TransactionId = "txn-recurring" },
        };

        var issues = new RecordingIssueRecorder();
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler: null, new RecordingRefundService { Throws = true }, paymentIssues: issues);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m, recurringAmount: 10m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        var issue = Assert.Single(issues.Issues);

        Assert.Equal(PaymentIssueKinds.RefundFailed, issue.Kind);
        Assert.Equal(("CheckoutSession", "session-1", "txn-onetime"), (issue.ReferenceType, issue.ReferenceId, issue.ProviderReference));
        Assert.Equal(30m, issue.Amount);
    }

    /// <summary>
    /// When one obligation fails the customer must not keep paying for the ones that succeeded. The refund
    /// goes through the durable refund service rather than straight to the gateway, so the gateway's own
    /// refund notification correlates to it instead of being quarantined for an operator.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenOneObligationFails_RefundsTheSettledOnes()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();

        // The up-front amount settles; the recurring interval is declined.
        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = context => context.Attempt.ObligationId == CheckoutObligations.OneTime
                ? new PaymentVerificationResult
                {
                    Status = PaymentStatus.Succeeded,
                    TransactionId = "txn-onetime",
                    ReportsAuthoritativeAmount = true,
                    Amount = context.Attempt.ExpectedAmount,
                    Currency = Currency,
                }
                : new PaymentVerificationResult { Status = PaymentStatus.Failed, TransactionId = "txn-recurring" },
        };

        var refundService = new RecordingRefundService();
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler: null, refundService);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m, recurringAmount: 10m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);

        var refunded = Assert.Single(refundService.Requests);

        Assert.Equal("txn-onetime", refunded.OriginalTransactionId);
        Assert.Equal("session-1", refunded.SessionId);
    }

    /// <summary>
    /// A checkout whose data-collection steps are unfinished must send the customer back rather than fail, so
    /// the distinction is reported instead of being collapsed into a generic error.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenAStepIsIncomplete_ReportsBlocked()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider());

        var session = CreateSession(oneTimeAmount: 30m);
        session.Steps.Insert(0, new CheckoutFlowStep { Key = "address", Order = 0, CollectData = true });
        sessionStore.Seed(session);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Blocked, result.Status);
        Assert.Equal("address", result.BlockingStepKey);
    }

    /// <summary>
    /// Nothing owed means nothing to settle, so a free checkout completes without ever contacting a provider.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenNothingIsOwed_CompletesWithoutAPayment()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 0m));

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Completed, result.Status);
        Assert.Equal(1, handler.CompletedCount);
        Assert.Equal(0, provider.BeginCallCount);
    }

    [Fact]
    public async Task TryCompleteAsync_WhenSessionIsMissing_ReportsNotFound()
    {
        var (engine, _) = CreateEngine(new InMemoryPaymentAttemptStore(), ConfirmingProvider());

        var result = await engine.TryCompleteAsync("missing", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.NotFound, result.Status);
    }

    /// <summary>
    /// Reversing a completed checkout is a refund, not a cancellation, so cancelling one must not quietly
    /// discard a purchase the customer already paid for and received.
    /// </summary>
    [Fact]
    public async Task CancelAsync_RefusesToCancelACompletedCheckout()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider());
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        var result = await engine.CancelAsync("session-1", "changed my mind", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.AlreadyCompleted, result.Status);
        Assert.Equal(CheckoutSessionStatus.Completed, (await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task CancelAsync_ReleasesTheRemoteResourcesOfPendingAttempts()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var (engine, sessionStore) = CreateEngine(attemptStore, provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var result = await engine.CancelAsync("session-1", "abandoned", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);
        Assert.Equal(1, provider.CancelCallCount);

        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));

        Assert.Equal(PaymentAttemptState.Canceled, attempt.State);
    }

    /// <summary>
    /// What a checkout held, such as its order, is let go when it is canceled or expires, so handlers hear of both.
    /// </summary>
    [Fact]
    public async Task CancelAsync_TellsTheHandlersWhy()
    {
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), new RecordingProvider(ProviderKey), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.CancelAsync("session-1", "changed my mind", TestContext.Current.CancellationToken);
        await engine.CancelAsync("session-1", "again", TestContext.Current.CancellationToken);

        Assert.Equal(["changed my mind"], handler.CanceledReasons);
    }

    /// <summary>
    /// Issue 1794: a payment that succeeded is left as it is when its checkout is canceled, so the handlers hear of the
    /// cancellation while it can still be saved with what they record.
    /// </summary>
    [Fact]
    public async Task CancelAsync_TellsTheHandlersBeforeTheCheckoutIsCanceled_AndLeavesASucceededPaymentAlone()
    {
        // Arrange: the payment succeeded, and the checkout never completed.
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = ConfirmingProvider();
        var refunds = new RecordingRefundService();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler, refunds);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.State = PaymentAttemptState.Succeeded;

        // Act
        var result = await engine.CancelAsync("session-1", "abandoned", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);
        Assert.Equal([("abandoned", CheckoutSessionStatus.AwaitingProvider)], handler.Canceling);
        Assert.Equal(["abandoned"], handler.CanceledReasons);
        Assert.Equal(PaymentAttemptState.Succeeded, attempt.State);
        Assert.Equal(0, provider.CancelCallCount);
        Assert.Empty(refunds.Requests);
    }

    [Fact]
    public async Task CancelAsync_WhenAHandlerCannotRecordTheCancellation_LeavesTheCheckoutAndItsPaymentOpen()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey);
        var handler = new RecordingHandler { OnCanceling = () => throw new InvalidOperationException("The database is down.") };
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.CancelAsync("session-1", "abandoned", TestContext.Current.CancellationToken));

        // Assert: nothing was canceled or given back at the provider either, which the open checkout wouldn't know of.
        Assert.Equal(CheckoutSessionStatus.AwaitingProvider, (await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(PaymentAttemptState.Pending, Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).State);
        Assert.Equal(0, provider.CancelCallCount);
        Assert.Empty(handler.CanceledReasons);
    }

    /// <summary>
    /// What replaces a checkout must not have the buyer pay twice. Only the provider knows of a payment the buyer just made, and
    /// it refuses to void one that was taken or is on its way. One that was turned off is never waited for.
    /// </summary>
    [Theory]
    [InlineData(PaymentAttemptState.Succeeded, false, ProviderKey, true, false)]
    [InlineData(PaymentAttemptState.Pending, true, ProviderKey, true, false)]
    [InlineData(PaymentAttemptState.Pending, false, ProviderKey, false, false)]
    [InlineData(PaymentAttemptState.Pending, false, ProviderKey, true, true)]
    [InlineData(PaymentAttemptState.Pending, false, "turned-off", true, true)]
    [InlineData(PaymentAttemptState.Failed, false, ProviderKey, true, true)]
    public async Task CancelUnlessPaidAsync_KeepsACheckoutThatWasPaid_AndNoOther(PaymentAttemptState state, bool isSettling, string providerKey, bool canBeVoided, bool cancels)
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var provider = new RecordingProvider(ProviderKey) { CancelSucceeds = canBeVoided };
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.State = state;
        attempt.SettlingUtc = isSettling ? DateTime.UtcNow : null;
        attempt.ProviderKey = providerKey;

        // Act
        var result = await engine.CancelUnlessPaidAsync("session-1", "replaced", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(cancels ? CheckoutCompletionStatus.Canceled : CheckoutCompletionStatus.Pending, result.Status);
        Assert.Equal(cancels ? CheckoutSessionStatus.Canceled : CheckoutSessionStatus.AwaitingProvider, (await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);
        Assert.Equal(cancels ? ["replaced"] : [], handler.CanceledReasons);

        // Never more than voided: money that was taken isn't given back without somebody deciding it.
        Assert.All(provider.Cancels, cancel => Assert.True(cancel.VoidOnly));
    }

    [Fact]
    public async Task ExpireAsync_TellsTheHandlers_ButNotForACompletedCheckout()
    {
        var handler = new RecordingHandler();
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.ExpireAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.ExpiredCount);
        Assert.Equal(CheckoutSessionStatus.Expired, (await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);

        var paid = CreateSession(oneTimeAmount: 30m);
        paid.SessionId = "session-2";
        sessionStore.Seed(paid);
        await engine.BeginPaymentAsync("session-2", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await engine.TryCompleteAsync("session-2", TestContext.Current.CancellationToken);

        await engine.ExpireAsync("session-2", TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.ExpiredCount);
    }

    /// <summary>
    /// The engine holds a per-session lock so two nodes cannot transition the same checkout at once. The
    /// loser reports pending rather than failing, because the checkout is about to succeed elsewhere.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenTheSessionLockIsHeldElsewhere_ReportsPending()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler: null, refundService: null, lockGranted: false);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Pending, result.Status);
    }

    /// <summary>
    /// A payment waiting on the buyer's bank with one provider (an AI agent's card) and the buyer then paying with
    /// another in the browser must never both settle. The first is canceled at its provider before the second begins.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_WithAnotherProvider_CancelsThePendingAttemptFirst()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var first = new RecordingProvider(ProviderKey);
        var second = new RecordingProvider("second");
        var (engine, sessionStore) = CreateEngine(attemptStore, first, otherProviders: second);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, first.CancelCallCount);
        Assert.Equal(1, second.BeginCallCount);

        var attempts = await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken);
        var released = Assert.Single(attempts, attempt => attempt.ProviderKey == ProviderKey);

        Assert.Equal(PaymentAttemptState.Canceled, released.State);
        Assert.True(released.IsSuperseded);
        Assert.Single(attempts, attempt => attempt.ProviderKey == "second" && attempt.State != PaymentAttemptState.Canceled);
    }

    [Fact]
    public async Task BeginPaymentAsync_WithAnotherProvider_WhenTheFirstWasPaid_BeginsNothing()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var first = new RecordingProvider(ProviderKey)
        {
            Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Succeeded },
        };
        var second = new RecordingProvider("second");
        var (engine, sessionStore) = CreateEngine(attemptStore, first, otherProviders: second);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(0, first.CancelCallCount);
        Assert.Equal(0, second.BeginCallCount);
    }

    [Fact]
    public async Task BeginPaymentAsync_WithAnotherProvider_WhenTheFirstCantBeCanceled_BeginsNothing()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var first = new RecordingProvider(ProviderKey) { CancelSucceeds = false };
        var second = new RecordingProvider("second");
        var (engine, sessionStore) = CreateEngine(attemptStore, first, otherProviders: second);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(0, second.BeginCallCount);

        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));

        Assert.NotEqual(PaymentAttemptState.Canceled, attempt.State);
    }

    /// <summary>
    /// A begin that ended without the provider's answer (a server error, a timeout) may have charged anyway. Another
    /// payment method waits until the provider can find such a charge, and never begins while it was paid.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_WithAnotherProvider_WhileTheFirstBeginIsUnanswered_BeginsNothing()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var clock = new TestClock(DateTime.UtcNow);
        var first = new RecordingProvider(ProviderKey) { BeginResult = () => PaymentBeginResult.Failure("Stripe answered 500.") };
        var second = new RecordingProvider("second");
        var (engine, sessionStore) = CreateEngine(attemptStore, first, clock: clock, otherProviders: second);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(0, first.CancelCallCount);
        Assert.Equal(0, second.BeginCallCount);

        // Later, the provider finds that the unanswered begin was paid: still nothing begins.
        clock.UtcNow = clock.UtcNow.AddMinutes(2);
        first.Verification = _ => new PaymentVerificationResult { Status = PaymentStatus.Succeeded };

        outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(0, first.CancelCallCount);
        Assert.Equal(0, second.BeginCallCount);
    }

    [Fact]
    public async Task BeginPaymentAsync_WithAnotherProvider_AfterAnUnansweredBeginThatTookNothing_CancelsItAndBegins()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var clock = new TestClock(DateTime.UtcNow);
        var first = new RecordingProvider(ProviderKey) { BeginResult = () => PaymentBeginResult.Failure("Stripe answered 500.") };
        var second = new RecordingProvider("second");
        var (engine, sessionStore) = CreateEngine(attemptStore, first, clock: clock, otherProviders: second);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        clock.UtcNow = clock.UtcNow.AddMinutes(2);

        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = "second" }, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal(1, first.CancelCallCount);
        Assert.Equal(1, second.BeginCallCount);
    }

    /// <summary>
    /// SEC-C1: a buyer begins a payment for one total, then changes the checkout (express shipping, an order bump, a
    /// taxed address) without beginning again and confirms the old payment. The engine must not complete a purchase
    /// that was paid for less than it now costs: it refunds what was taken and records an issue instead.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TryCompleteAsync_WhenTheInvoiceGrewAfterThePaymentBegan_RefusesRefundsAndRecordsAnIssue(bool authoritativeAmount)
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var refunds = new RecordingRefundService();
        var issues = new RecordingIssueRecorder();
        var provider = new RecordingProvider(ProviderKey)
        {
            Verification = context => new PaymentVerificationResult
            {
                Status = PaymentStatus.Succeeded,
                TransactionId = "txn-" + context.Attempt.ObligationId,
                ReportsAuthoritativeAmount = authoritativeAmount,
                Amount = authoritativeAmount ? context.Attempt.ExpectedAmount : 0m,
                Currency = Currency,
            },
        };

        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler, refunds, paymentIssues: issues);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        var begun = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        Assert.True(begun.Succeeded);

        // The buyer switches to express shipping after the payment was begun for 30.
        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);
        var invoice = session.GetOrCreate<CheckoutInvoice>();
        invoice.InitialPaymentAmount = 45m;
        invoice.DueNow = 45m;
        invoice.GrandTotal = 45m;
        session.Put(invoice);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.NotEqual(CheckoutCompletionStatus.Completed, result.Status);
        Assert.Equal(0, handler.CompletingCount);

        var refund = Assert.Single(refunds.Requests);
        Assert.Equal("txn-" + CheckoutObligations.OneTime, refund.OriginalTransactionId);

        var issue = Assert.Single(issues.Issues);
        Assert.Equal(PaymentIssueKinds.PaymentShortOfInvoice, issue.Kind);
        Assert.Equal("session-1", issue.ReferenceId);
    }

    /// <summary>
    /// A payment that covers the invoice as it is now still completes, so the check refuses only what is short.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenTheInvoiceShrankAfterThePaymentBegan_StillCompletes()
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var session = await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken);
        var invoice = session.GetOrCreate<CheckoutInvoice>();

        // A code came off after the payment was begun for 30: the invoice is 20 now.
        invoice.InitialPaymentAmount = 20m;
        invoice.DueNow = 20m;
        invoice.GrandTotal = 20m;
        session.Put(invoice);

        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        Assert.Equal(CheckoutCompletionStatus.Completed, result.Status);
        Assert.Equal(1, handler.CompletingCount);
    }

    private static RecordingProvider ConfirmingProvider()
        => new(ProviderKey)
        {
            Verification = context => new PaymentVerificationResult
            {
                Status = PaymentStatus.Succeeded,
                TransactionId = "txn-" + context.Attempt.ObligationId,
                ReportsAuthoritativeAmount = true,
                Amount = context.Attempt.ExpectedAmount,
                Currency = Currency,
            },
        };

    /// <summary>
    /// Paying off an existing balance with a promise to pay later would mark it paid with nothing collected, so
    /// the engine refuses before the provider is even called.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_WhenSettlingAnExistingBalance_RefusesAProviderThatDefersPayment()
    {
        // Arrange
        var begun = false;
        var provider = new RecordingProvider(ProviderKey)
        {
            OnBegin = () =>
            {
                begun = true;

                return Task.CompletedTask;
            },
        };
        provider.Capabilities.DefersPayment = true;

        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), provider);
        var session = CreateSession(oneTimeAmount: 30m);
        session.SettlesExistingBalance = true;
        sessionStore.Seed(session);

        // Act
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(outcome.Succeeded);
        Assert.False(begun);
    }

    /// <summary>
    /// The same provider remains fine for a new purchase.
    /// </summary>
    [Fact]
    public async Task BeginPaymentAsync_ForANewPurchase_AcceptsAProviderThatDefersPayment()
    {
        // Arrange
        var provider = new RecordingProvider(ProviderKey);
        provider.Capabilities.DefersPayment = true;

        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), provider);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        // Act
        var outcome = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(outcome.Succeeded);
    }

    /// <summary>
    /// Round 4: the store gives attempts back in no set order, and the payment issue for a payment short of the invoice
    /// named the last one returned. It names the latest payment of the obligation.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenSeveralPaymentsFallShort_NamesTheLatestPaymentInTheIssue()
    {
        var now = DateTime.UtcNow;

        // The store returns the later payment first.
        var attemptStore = new InMemoryPaymentAttemptStore(
            SucceededAttempt("attempt-later", "txn-later", 20m, now.AddMinutes(-1)),
            SucceededAttempt("attempt-earlier", "txn-earlier", 10m, now.AddMinutes(-5)));

        var issues = new RecordingIssueRecorder();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), paymentIssues: issues);
        sessionStore.Seed(CreateSession(oneTimeAmount: 45m));

        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        var issue = Assert.Single(issues.Issues);
        Assert.Equal(PaymentIssueKinds.PaymentShortOfInvoice, issue.Kind);
        Assert.Equal("txn-later", issue.ProviderReference);
        Assert.Equal(30m, issue.Amount);
    }

    /// <summary>
    /// Round 4: a charge the server makes without the payer present is marked on its attempt when it is begun, so a
    /// decline reported later, by a webhook or the sweep, is not counted by the card-testing protection.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BeginPaymentAsync_KeepsWhetherThePaymentIsOffSessionOnItsAttempt(bool offSession)
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey));
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        var providerData = offSession ? new Dictionary<string, string> { [CheckoutPaymentDataKeys.OffSession] = "true" } : null;

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey, ProviderData = providerData }, TestContext.Current.CancellationToken);

        Assert.Equal(offSession, Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).IsOffSession);
    }

    /// <summary>
    /// RL-2 owner decision (b): whether the begin came through a private proxy whose forwarded address no one applied is
    /// kept on the checkout next to the network, so a decline reported later, by a webhook or the sweep, is judged by it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BeginPaymentAsync_KeepsWhetherTheNetworkIsASharedProxy(bool networkIsProxy)
    {
        var attemptStore = new InMemoryPaymentAttemptStore();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey));
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey, ClientNetworkKey = "10.0.0.5", ClientNetworkIsProxy = networkIsProxy }, TestContext.Current.CancellationToken);

        Assert.True((await sessionStore.GetAsync("session-1", TestContext.Current.CancellationToken)).TryGet<CheckoutClientInfo>(out var client));

        Assert.Equal("10.0.0.5", client.NetworkKey);
        Assert.Equal(networkIsProxy, client.NetworkIsProxy);
    }

    /// <summary>
    /// Issue 1798, item 1: a payment declined when it was begun leaves a failed attempt, and the next completion check (a
    /// status poll sent before the buyer paid again) failed the whole checkout. Nothing new was declined and nothing was
    /// paid, so the buyer is asked to pay again, and the next payment completes the checkout.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_AfterAPaymentWasDeclinedAtBegin_AsksTheBuyerToPayAgain()
    {
        // Arrange
        var handler = new RecordingHandler();
        var provider = ConfirmingProvider();
        provider.BeginResult = () => PaymentBeginResult.Decline("The card was declined.");

        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), provider, handler);
        var session = CreateSession(oneTimeAmount: 30m);
        sessionStore.Seed(session);

        // Act
        var declined = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var polled = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);
        var statusAfterThePoll = session.Status;

        provider.BeginResult = null;
        var paid = await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        var completed = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(declined.Declined);
        Assert.Equal((CheckoutCompletionStatus.Blocked, CheckoutConstants.PaymentStepKey), (polled.Status, polled.BlockingStepKey));
        Assert.Contains("declined", polled.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(CheckoutSessionStatus.Pending, statusAfterThePoll);
        Assert.False(handler.FailedCalled);
        Assert.True(paid.Succeeded);
        Assert.Equal(CheckoutCompletionStatus.Completed, completed.Status);
    }

    /// <summary>
    /// A check the sweep or a page makes isn't something the buyer did, so it doesn't give a declined checkout, and what it
    /// holds, another whole lifetime: it expires as long after the buyer's last change as any other.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_AfterAnEarlierDecline_DoesNotKeepTheCheckoutOpenLonger()
    {
        // Arrange
        var now = new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        var attempts = new InMemoryPaymentAttemptStore();
        var declined = SucceededAttempt("attempt-1", "txn-1", 30m, now.AddHours(-23));
        declined.State = PaymentAttemptState.Failed;
        await attempts.CreateAsync(declined, TestContext.Current.CancellationToken);

        var (engine, sessionStore) = CreateEngine(attempts, ConfirmingProvider(), clock: new TestClock(now));
        var session = CreateSession(oneTimeAmount: 30m);
        session.Status = CheckoutSessionStatus.PaymentPending;
        session.ModifiedUtc = now.AddHours(-23);
        sessionStore.Seed(session);

        // Act
        var checkedAgain = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Blocked, checkedAgain.Status);
        Assert.Equal((CheckoutSessionStatus.Pending, now.AddHours(-23)), (session.Status, session.ModifiedUtc));
    }

    /// <summary>
    /// Issue 1798, item 1: after a declined card the buyer covers everything with a gift card or a code. The invoice asks for
    /// no card any more, so the old decline asks nobody to pay again, and the checkout completes.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_AfterADecline_WhenNothingIsOwedAnyMore_Completes()
    {
        // Arrange
        var provider = ConfirmingProvider();
        provider.BeginResult = () => PaymentBeginResult.Decline("The card was declined.");

        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), provider, new RecordingHandler());
        var session = CreateSession(oneTimeAmount: 30m);
        sessionStore.Seed(session);
        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        // Act
        session.Put(CreateSession(oneTimeAmount: 0m).GetOrCreate<CheckoutInvoice>());
        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((CheckoutCompletionStatus.Completed, null), (result.Status, result.ErrorMessage));
    }

    /// <summary>
    /// Issue 1798, item 1: the same for a payment the card-testing protection ended after too many declined cards, while
    /// the checkout waited for its provider. It goes back to being the buyer's, and further polls leave its time alone, so an
    /// abandoned one still expires.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_AfterThePaymentWasEndedByDeclines_GivesTheCheckoutBackToTheBuyer()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var clock = new TestClock(DateTime.UtcNow);
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey), handler, clock: clock);
        var session = CreateSession(oneTimeAmount: 30m);
        sessionStore.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken)).State = PaymentAttemptState.Failed;

        // Act
        var first = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);
        var modified = session.ModifiedUtc;
        clock.UtcNow = clock.UtcNow.AddMinutes(5);
        var second = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Blocked, first.Status);
        Assert.Equal(CheckoutCompletionStatus.Blocked, second.Status);
        Assert.Equal(CheckoutSessionStatus.Pending, session.Status);
        Assert.Equal(modified, session.ModifiedUtc);
        Assert.False(handler.FailedCalled);
    }

    /// <summary>
    /// Issue 1798, item 1: a checkout can take two payments. While the bank settles one, nobody is asked to pay again for the
    /// other that was declined: what becomes of the checkout is only known once the first is. That goes for one its provider
    /// can't vouch for too. A payment that only waits for the buyer waits for nobody else, so they are asked.
    /// </summary>
    [Theory]
    [InlineData(PaymentStatus.Processing, false, CheckoutCompletionStatus.Pending, CheckoutSessionStatus.PaymentPending)]
    [InlineData(PaymentStatus.Unknown, false, CheckoutCompletionStatus.Pending, CheckoutSessionStatus.PaymentPending)]
    [InlineData(PaymentStatus.Unknown, true, CheckoutCompletionStatus.Blocked, CheckoutSessionStatus.Pending)]
    public async Task TryCompleteAsync_AfterADecline_AsksTheBuyerOnlyWhenNoOtherPaymentIsOnItsWay(PaymentStatus other, bool awaitsPayer, CheckoutCompletionStatus expected, CheckoutSessionStatus expectedSession)
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var provider = new RecordingProvider(ProviderKey) { Verification = _ => new PaymentVerificationResult { Status = other, AwaitsPayer = awaitsPayer } };
        var (engine, sessionStore) = CreateEngine(attemptStore, provider, handler);
        var session = CreateSession(oneTimeAmount: 30m, recurringAmount: 10m);
        sessionStore.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken), attempt => attempt.ObligationId != CheckoutObligations.OneTime).State = PaymentAttemptState.Failed;

        // Act
        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((expected, expectedSession), (result.Status, session.Status));
        Assert.False(handler.FailedCalled);
    }

    /// <summary>
    /// A charge the server made without the payer has no buyer to pay again, so its checkout still ends.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_AfterAChargeWithoutThePayerFailed_StillFailsTheCheckout()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var handler = new RecordingHandler();
        var (engine, sessionStore) = CreateEngine(attemptStore, new RecordingProvider(ProviderKey), handler);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);

        var attempt = Assert.Single(await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken));
        attempt.IsOffSession = true;
        attempt.State = PaymentAttemptState.Failed;

        // Act
        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        Assert.True(handler.FailedCalled);
    }

    /// <summary>
    /// A checkout that collected one of its two payments and had the other declined earlier still gives the first one back:
    /// only a checkout nothing was paid for is left open.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenOneObligationWasDeclinedEarlierAndAnotherSettled_StillRefundsAndFails()
    {
        // Arrange
        var attemptStore = new InMemoryPaymentAttemptStore();
        var refunds = new RecordingRefundService();
        var (engine, sessionStore) = CreateEngine(attemptStore, ConfirmingProvider(), handler: null, refunds);
        sessionStore.Seed(CreateSession(oneTimeAmount: 30m, recurringAmount: 10m));

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        (await attemptStore.GetBySessionAsync("session-1", TestContext.Current.CancellationToken))
            .Single(attempt => attempt.ObligationId != CheckoutObligations.OneTime).State = PaymentAttemptState.Failed;

        // Act
        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        Assert.Single(refunds.Requests);
    }

    /// <summary>
    /// Issue 1798, item 7: undoing a checkout asked for a refund of a promise to pay later (Pay Later, a bank transfer,
    /// cash on delivery). No money moved, so there is nothing to give back, and the refund it recorded waited for an
    /// operator to return money nobody had paid.
    /// </summary>
    [Fact]
    public async Task TryCompleteAsync_WhenTheCheckoutIsUndone_NeverRefundsAPaymentThatWasOnlyPromised()
    {
        // Arrange
        var refunds = new RecordingRefundService();
        var issues = new RecordingIssueRecorder();
        var provider = new RecordingProvider(ProviderKey)
        {
            Capabilities = new PaymentProviderCapabilities { SupportsOneTimePayments = true, DefersPayment = true },
            Verification = context => new PaymentVerificationResult
            {
                Status = PaymentStatus.Succeeded,
                TransactionId = "promise-1",
                Amount = context.Attempt.ExpectedAmount,
                Currency = Currency,
            },
        };

        var (engine, sessionStore) = CreateEngine(new InMemoryPaymentAttemptStore(), provider, handler: null, refunds, paymentIssues: issues);
        var session = CreateSession(oneTimeAmount: 30m);
        sessionStore.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        GrowInvoice(session, 45m);

        // Act
        var result = await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Failed, result.Status);
        Assert.Empty(refunds.Requests);
        Assert.DoesNotContain("refunded", result.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(issues.Issues, issue => issue.Message.Contains("was refunded", StringComparison.Ordinal));
    }

    /// <summary>
    /// Issue 1798, item 7: a refund the provider answered with "failed" throws nothing, so it counted as money given back
    /// and nobody was told. Staff now see it as a payment issue, as they do when the refund throws.
    /// </summary>
    [Theory]
    [InlineData(RefundStatus.Failed, 1)]
    [InlineData(RefundStatus.Canceled, 1)]
    [InlineData(RefundStatus.Pending, 0)]
    [InlineData(RefundStatus.Succeeded, 0)]
    public async Task TryCompleteAsync_WhenTheRefundOfAnUndoneCheckoutEnds_RecordsAnIssueOnlyWhenItFailed(RefundStatus status, int expectedIssues)
    {
        // Arrange
        var issues = new RecordingIssueRecorder();
        var (engine, sessionStore) = CreateEngine(
            new InMemoryPaymentAttemptStore(),
            ConfirmingProvider(),
            handler: null,
            new RecordingRefundService { Status = status, FailureReason = "The card was closed." },
            paymentIssues: issues);
        var session = CreateSession(oneTimeAmount: 30m);
        sessionStore.Seed(session);

        await engine.BeginPaymentAsync("session-1", new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        GrowInvoice(session, 45m);

        // Act
        await engine.TryCompleteAsync("session-1", TestContext.Current.CancellationToken);

        // Assert
        var failed = issues.Issues.Where(issue => issue.Kind == PaymentIssueKinds.RefundFailed).ToArray();
        Assert.Equal(expectedIssues, failed.Length);
        Assert.All(failed, issue => Assert.Equal((30m, "The card was closed."), (issue.Amount, issue.Error)));
    }

    // The buyer changes the checkout after paying for less, which undoes it.
    private static void GrowInvoice(CheckoutSession session, decimal total)
    {
        var invoice = session.GetOrCreate<CheckoutInvoice>();
        invoice.InitialPaymentAmount = total;
        invoice.DueNow = total;
        invoice.GrandTotal = total;
        session.Put(invoice);
    }

    private static PaymentAttempt SucceededAttempt(string attemptId, string transactionId, decimal amount, DateTime createdUtc)
        => new()
        {
            ItemId = attemptId,
            SessionId = "session-1",
            ProviderKey = ProviderKey,
            ObligationId = CheckoutObligations.OneTime,
            ExpectedAmount = amount,
            ConfirmedAmount = amount,
            Currency = Currency,
            State = PaymentAttemptState.Succeeded,
            TransactionId = transactionId,
            CreatedUtc = createdUtc,
            UpdatedUtc = createdUtc,
        };

    private static CheckoutSession CreateSession(decimal oneTimeAmount, decimal recurringAmount = 0m)
    {
        var session = new CheckoutSession
        {
            SessionId = "session-1",
            Status = CheckoutSessionStatus.Pending,
            Currency = Currency,
        };

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = CheckoutConstants.PaymentStepKey,
            Order = int.MaxValue,
            CollectData = false,
        });

        var lineItems = new List<CheckoutLineItem>();

        if (oneTimeAmount > 0m)
        {
            lineItems.Add(new CheckoutLineItem { ItemId = "one-time", Quantity = 1, UnitPrice = oneTimeAmount });
        }

        if (recurringAmount > 0m)
        {
            lineItems.Add(new CheckoutLineItem
            {
                ItemId = "recurring",
                Quantity = 1,
                UnitPrice = recurringAmount,
                Plan = new RecurringPlan { DurationType = DurationType.Month, BillingDuration = 1 },
            });
        }

        session.Put(new CheckoutInvoice
        {
            Currency = Currency,
            InitialPaymentAmount = oneTimeAmount > 0m ? oneTimeAmount : null,
            FirstRecurringPaymentAmount = recurringAmount > 0m ? recurringAmount : null,
            DueNow = oneTimeAmount + recurringAmount,
            GrandTotal = oneTimeAmount + recurringAmount,
            LineItems = [.. lineItems],
        });

        return session;
    }

    private static (DefaultCheckoutEngine Engine, InMemoryCheckoutSessionStore SessionStore) CreateEngine(
        InMemoryPaymentAttemptStore attemptStore,
        RecordingProvider provider,
        RecordingHandler handler = null,
        RecordingRefundService refundService = null,
        bool lockGranted = true,
        bool supportsRecurring = true,
        IPaymentIssueRecorder paymentIssues = null,
        TestClock clock = null,
        params RecordingProvider[] otherProviders)
    {
        var sessionStore = new InMemoryCheckoutSessionStore();

        var providerResolver = new Mock<ICheckoutPaymentProviderResolver>();
        providerResolver.Setup(r => r.GetProvider(ProviderKey)).Returns(provider);

        foreach (var other in otherProviders)
        {
            providerResolver.Setup(r => r.GetProvider(other.Key)).Returns(other);
        }

        var recurringResolver = new Mock<ICheckoutRecurringPaymentProviderResolver>();
        recurringResolver
            .Setup(r => r.GetProvider(ProviderKey))
            .Returns(supportsRecurring ? provider : null);

        var reconciliation = new CheckoutReconciliationService(
            attemptStore,
            providerResolver.Object,
            new TestClock(DateTime.UtcNow),
            NullLogger<CheckoutReconciliationService>.Instance);

        var distributedLock = new Mock<IDistributedLock>();
        distributedLock
            .Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((new NoopLocker(), lockGranted));

        var engine = new DefaultCheckoutEngine(
            sessionStore,
            attemptStore,
            providerResolver.Object,
            recurringResolver.Object,
            reconciliation,
            refundService ?? new RecordingRefundService(),
            handler is null ? [] : [handler],
            distributedLock.Object,
            new Mock<ISession>().Object,
            clock ?? new TestClock(DateTime.UtcNow),
            NullLogger<DefaultCheckoutEngine>.Instance,
            paymentRecorders: new CheckoutPaymentRecorders(paymentIssues));

        return (engine, sessionStore);
    }

    private sealed class RecordingProvider : ICheckoutPaymentProvider, ICheckoutRecurringPaymentProvider
    {
        public RecordingProvider(string key)
            => Key = key;

        public string Key { get; }

        public string DisplayName => Key;

        public PaymentProviderCapabilities Capabilities { get; set; } = new()
        {
            SupportsOneTimePayments = true,
            SupportsRecurringPayments = true,
            SupportsCombinedOneTimeAndRecurring = true,
        };

        public Func<VerifyPaymentContext, PaymentVerificationResult> Verification { get; set; }
            = _ => new PaymentVerificationResult { Status = PaymentStatus.Unknown };

        public Func<Task> OnBegin { get; set; }

        public Func<PaymentBeginResult> BeginResult { get; set; }

        public int BeginCallCount { get; private set; }

        public int CancelCallCount
            => Cancels.Count;

        public List<CancelPaymentContext> Cancels { get; } = [];

        public async Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
        {
            BeginCallCount++;

            if (OnBegin is not null)
            {
                await OnBegin();
            }

            return BeginResult?.Invoke() ?? PaymentBeginResult.Success("provider-ref");
        }

        public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(Verification(context));

        public bool CancelSucceeds { get; set; } = true;

        public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        {
            Cancels.Add(context);

            return Task.FromResult(CancelSucceeds ? PaymentCancelResult.Success() : PaymentCancelResult.Failure("can't cancel"));
        }

        public int BeginRecurringCallCount { get; private set; }

        public BeginRecurringPaymentContext LastRecurringContext { get; private set; }

        public Task<PaymentBeginResult> BeginRecurringAsync(BeginRecurringPaymentContext context, CancellationToken cancellationToken = default)
        {
            BeginRecurringCallCount++;
            LastRecurringContext = context;

            return Task.FromResult(PaymentBeginResult.Success("provider-ref"));
        }

        public Task<RecurringCancelResult> CancelRecurringAsync(CancelRecurringPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(RecurringCancelResult.Success());

        public Task<RecurringPauseResult> PauseRecurringAsync(PauseRecurringPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(RecurringPauseResult.Success());

        public Task<RecurringUpdateResult> UpdateRecurringAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(RecurringUpdateResult.Success());
    }

    private sealed class RecordingHandler : CheckoutHandlerBase
    {
        public int CompletingCount { get; private set; }

        public int CompletedCount { get; private set; }

        public bool FailedCalled { get; private set; }

        public List<string> CanceledReasons { get; } = [];

        public List<(string Reason, CheckoutSessionStatus Status)> Canceling { get; } = [];

        public Action OnCanceling { get; set; }

        public int ExpiredCount { get; private set; }

        public override Task CancelingAsync(CheckoutFlowCancelingContext context, CancellationToken cancellationToken = default)
        {
            Canceling.Add((context.Reason, ((CheckoutSession)context.Flow.Session).Status));
            OnCanceling?.Invoke();

            return Task.CompletedTask;
        }

        public override Task CanceledAsync(CheckoutFlowCanceledContext context)
        {
            CanceledReasons.Add(context.Reason);

            return Task.CompletedTask;
        }

        public override Task ExpiredAsync(CheckoutFlowExpiredContext context)
        {
            ExpiredCount++;

            return Task.CompletedTask;
        }

        public override Task CompletingAsync(CheckoutFlowCompletingContext context)
        {
            CompletingCount++;

            return Task.CompletedTask;
        }

        public override Task CompletedAsync(CheckoutFlowCompletedContext context)
        {
            CompletedCount++;

            return Task.CompletedTask;
        }

        public Action<CheckoutFlowFailedContext> OnFailed { get; set; }

        public override Task FailedAsync(CheckoutFlowFailedContext context)
        {
            FailedCalled = true;
            OnFailed?.Invoke(context);

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingIssueRecorder : IPaymentIssueRecorder
    {
        public List<PaymentIssue> Issues { get; } = [];

        public Task<bool> RecordAsync(PaymentIssue issue, CancellationToken cancellationToken = default)
        {
            Issues.Add(issue);

            return Task.FromResult(true);
        }
    }

    private sealed class RecordingRefundService : ICheckoutRefundService
    {
        public List<RequestPaymentRefundContext> Requests { get; } = [];

        public bool Throws { get; set; }

        public RefundStatus Status { get; set; } = RefundStatus.Succeeded;

        public string FailureReason { get; set; }

        public Task<PaymentRefund> RequestRefundAsync(RequestPaymentRefundContext context, CancellationToken cancellationToken = default)
        {
            Requests.Add(context);

            if (Throws)
            {
                throw new InvalidOperationException("The gateway is down.");
            }

            return Task.FromResult(new PaymentRefund
            {
                ItemId = "refund-" + Requests.Count,
                SessionId = context.SessionId,
                OriginalTransactionId = context.OriginalTransactionId,
                Status = Status,
                FailureReason = FailureReason,
            });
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
