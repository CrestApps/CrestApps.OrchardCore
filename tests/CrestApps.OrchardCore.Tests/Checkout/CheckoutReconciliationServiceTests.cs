using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Entities;
using Xunit;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Tests.Checkout;

public sealed class CheckoutReconciliationServiceTests
{
    private const string ProviderKey = "test-provider";
    private const string SessionId = "session-1";

    [Fact]
    public async Task ReconcileAsync_WhenProviderConfirmsSuccess_RecordsPaymentAndSettles()
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
            TransactionId = "txn-1",
            ReportsAuthoritativeAmount = true,
            Amount = 42m,
            Currency = "USD",
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.IsFullySettled);
        Assert.Contains("obligation-1", result.SettledObligationIds);
        Assert.Equal(PaymentAttemptState.Succeeded, attempt.State);

        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.True(metadata.Payments.ContainsKey("txn-1"));
        Assert.Equal(42m, metadata.Payments["txn-1"].Amount);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderStatusUnknown_LeavesObligationOutstanding()
    {
        // Arrange: this is the orphan-prevention guarantee. A pending attempt whose provider cannot yet
        // confirm success must never be treated as paid.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
        Assert.Empty(result.SettledObligationIds);
        Assert.Equal(PaymentAttemptState.Pending, attempt.State);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderReportsFailure_ObligationFailsAndIsNotSettled()
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Failed,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.FailedObligationIds);
        Assert.Equal(PaymentAttemptState.Failed, attempt.State);

        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.Empty(metadata.Payments);
    }

    [Fact]
    public async Task ReconcileAsync_WhenOneOfTwoObligationsOutstanding_IsNotFullySettled()
    {
        // Arrange: partial multi-obligation failure must never report the whole checkout as paid.
        var settled = NewAttempt("obligation-1", PaymentAttemptState.Succeeded);
        settled.TransactionId = "txn-1";

        var pending = NewAttempt("obligation-2", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(settled, pending);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1", "obligation-2"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.SettledObligationIds);
        Assert.Contains("obligation-2", result.OutstandingObligationIds);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderNotRegistered_LeavesObligationOutstanding()
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        attempt.ProviderKey = "missing-provider";
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
        Assert.Equal(0, provider.VerifyCallCount);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderReportsUnderpayment_DoesNotSettle()
    {
        // Arrange: a provider that claims success but charged less than the attempt expected must never
        // settle the obligation, otherwise an underpaid checkout would show as fully paid.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
            TransactionId = "txn-1",
            ReportsAuthoritativeAmount = true,
            Amount = 1m,
            Currency = "USD",
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
        Assert.NotEqual(PaymentAttemptState.Succeeded, attempt.State);

        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.Empty(metadata.Payments);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderReportsWrongCurrency_DoesNotSettle()
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
            TransactionId = "txn-1",
            ReportsAuthoritativeAmount = true,
            Amount = 42m,
            Currency = "EUR",
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
    }

    [Fact]
    public async Task ReconcileAsync_WhenProviderSucceedsWithoutTransactionId_DoesNotSettle()
    {
        // Arrange: a confirmation with no transaction id cannot be recorded, so it must never settle.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
            ReportsAuthoritativeAmount = true,
            Amount = 42m,
            Currency = "USD",
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
    }

    [Fact]
    public async Task ReconcileAsync_WhenDeferredProviderConfirms_SettlesWithoutAmountCrossCheck()
    {
        // Arrange: a deferred provider (for example Pay Later) never moves money at a processor, so it
        // reports success without an authoritative amount. The transaction id is enough to record it.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Succeeded,
            TransactionId = "deferred-1",
            ReportsAuthoritativeAmount = false,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.IsFullySettled);
        Assert.Contains("obligation-1", result.SettledObligationIds);

        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.Equal(42m, metadata.Payments["deferred-1"].Amount);
    }

    [Fact]
    public async Task ReconcileAsync_IsIdempotent_WhenRunTwice()
    {
        // Arrange: because the payment metadata is a pure projection of the durable ledger, reconciling
        // twice must not double-record or lose the confirmed payment.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Succeeded);
        attempt.TransactionId = "txn-1";
        attempt.ConfirmedAmount = 42m;
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.IsFullySettled);
        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.Single(metadata.Payments);
        Assert.Equal(0, provider.VerifyCallCount);
    }

    [Fact]
    public async Task ReconcileAsync_WhenAttemptOmittedFromExpectedSet_IsStillEvaluated()
    {
        // Arrange: an outstanding attempt that the caller forgot to list must not be silently dropped and
        // reported as fully settled.
        var pending = NewAttempt("obligation-hidden", PaymentAttemptState.Pending);
        var store = new InMemoryPaymentAttemptStore(pending);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act: the expected set is empty, yet the durable attempt must still be reconciled.
        var result = await service.ReconcileAsync(session, [], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-hidden", result.OutstandingObligationIds);
    }

    [Fact]
    public async Task ReconcileAsync_WhenSucceededAttemptHasNoTransactionId_DoesNotSettle()
    {
        // Arrange: a persisted "succeeded" attempt that carries no provider transaction id is inconsistent
        // and must never complete a checkout, because it would contribute no payment record.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Succeeded);
        attempt.TransactionId = null;
        var store = new InMemoryPaymentAttemptStore(attempt);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
        Assert.True(session.TryGet<PaymentsMetadata>(out var metadata));
        Assert.Empty(metadata.Payments);
    }

    [Fact]
    public async Task ReconcileAsync_WhenAnEndedAttemptHasANewerOpenAttempt_LeavesObligationOutstanding()
    {
        // Arrange: a payment canceled after too many declined cards, then paid again with a newer attempt still waiting
        // on the bank. The ended attempt must not fail the checkout while the newer one can still succeed.
        var canceled = NewAttempt("obligation-1", PaymentAttemptState.Failed);
        var retry = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        retry.ItemId = "attempt-retry";

        var store = new InMemoryPaymentAttemptStore(canceled, retry);

        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult
        {
            Status = PaymentStatus.Unknown,
        });

        var service = CreateService(store, provider);
        var session = NewSession();

        // Act
        var result = await service.ReconcileAsync(session, ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.IsFullySettled);
        Assert.Empty(result.FailedObligationIds);
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
    }

    /// <summary>
    /// Round 4: an off-session charge on a saved card (a staff charge, an installment autopay) that came back processing
    /// and failed later is found by the sweep. It has no card tester behind it, so it is never counted as a decline.
    /// </summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task ReconcileAsync_WhenAPendingPaymentFails_CountsTheDeclineOnlyForAPayerPresent(bool offSession, int expectedDeclines)
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        attempt.IsOffSession = offSession;

        var store = new InMemoryPaymentAttemptStore(attempt);
        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult { Status = PaymentStatus.Failed });
        var declines = new Moq.Mock<IPaymentDeclineRecorder>();
        var service = new CheckoutReconciliationService(store, new CheckoutPaymentProviderResolver([provider]), new TestClock(DateTime.UtcNow), NullLogger<CheckoutReconciliationService>.Instance, declines.Object);

        // Act
        await service.ReconcileAsync(NewSession(), ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentAttemptState.Failed, attempt.State);
        declines.Verify(recorder => recorder.RecordAsync(Moq.It.IsAny<CheckoutSession>(), attempt, Moq.It.IsAny<CancellationToken>()), Moq.Times.Exactly(expectedDeclines));
    }

    /// <summary>
    /// Issue 1798, item 4: a payment that was canceled, ran out of time or was never answered fails without anyone's card
    /// being declined, and counted against the buyer, their network and the store as if one had been.
    /// </summary>
    [Fact]
    public async Task ReconcileAsync_WhenAPaymentEndedWithoutADecline_CountsNothing()
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult { Status = PaymentStatus.Failed, EndedWithoutDecline = true });
        var declines = new Moq.Mock<IPaymentDeclineRecorder>();
        var service = new CheckoutReconciliationService(new InMemoryPaymentAttemptStore(attempt), new CheckoutPaymentProviderResolver([provider]), new TestClock(DateTime.UtcNow), NullLogger<CheckoutReconciliationService>.Instance, declines.Object);

        // Act
        await service.ReconcileAsync(NewSession(), ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentAttemptState.Failed, attempt.State);
        declines.Verify(recorder => recorder.RecordAsync(Moq.It.IsAny<CheckoutSession>(), Moq.It.IsAny<PaymentAttempt>(), Moq.It.IsAny<CancellationToken>()), Moq.Times.Never());
    }

    /// <summary>
    /// Issue 1798, item 1: the caller has to know whether a failure is news. One that is found now, or a payment the bank
    /// returned, is; a decline the buyer was told about before the check is not.
    /// </summary>
    [Theory]
    [InlineData(PaymentAttemptState.Failed, false, true)]
    [InlineData(PaymentAttemptState.Failed, true, false)]
    [InlineData(PaymentAttemptState.Pending, false, false)]
    [InlineData(PaymentAttemptState.Canceled, false, false)]
    [InlineData(PaymentAttemptState.Returned, false, false)]
    public async Task ReconcileAsync_SaysWhetherTheFailuresAreEarlierDeclines(PaymentAttemptState before, bool offSession, bool expected)
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", before);
        attempt.IsOffSession = offSession;
        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult { Status = PaymentStatus.Failed });

        // Act
        var result = await CreateService(new InMemoryPaymentAttemptStore(attempt), provider).ReconcileAsync(NewSession(), ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("obligation-1", result.FailedObligationIds);
        Assert.Equal(expected, result.HasOnlyEarlierDeclines);
    }

    /// <summary>
    /// Issue 1798, item 1: a payment whose provider was turned off can't be asked about. One that reached the provider, or whose
    /// charge was never answered, may have been taken, so nobody is asked to pay for something else of the checkout meanwhile.
    /// </summary>
    [Theory]
    [InlineData("ref-1", false, true)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public async Task ReconcileAsync_WhenThePaymentsProviderIsGone_SaysWhetherItMayBeOnItsWay(string reference, bool unanswered, bool expected)
    {
        // Arrange
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        attempt.ProviderReference = reference;
        attempt.IsUnanswered = unanswered;

        // Act
        var result = await CreateService(new InMemoryPaymentAttemptStore(attempt)).ReconcileAsync(NewSession(), ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("obligation-1", result.OutstandingObligationIds);
        Assert.Equal(expected, result.HasPaymentUnderWay);
    }

    [Fact]
    public async Task ReconcileAsync_WhenAnUnansweredChargeFailed_DoesNotKeepTheErrorOfTheConnectionAsItsReason()
    {
        // Arrange: the reason of a failed charge is told to the payer.
        var attempt = NewAttempt("obligation-1", PaymentAttemptState.Pending);
        attempt.IsOffSession = true;
        attempt.IsUnanswered = true;
        attempt.FailureReason = "An error occurred while sending the request to 10.0.0.4.";
        var provider = new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult { Status = PaymentStatus.Failed });

        // Act
        await CreateService(new InMemoryPaymentAttemptStore(attempt), provider).ReconcileAsync(NewSession(), ["obligation-1"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((PaymentAttemptState.Failed, null), (attempt.State, attempt.FailureReason));
    }

    /// <summary>
    /// A payment that is over is nothing to wait for. The buyer covered what it was for another way, and pays the rest next: a
    /// checkout taken for one that waits for its provider would tell them to wait for a payment that doesn't exist.
    /// </summary>
    [Theory]
    [InlineData(PaymentAttemptState.Failed, false)]
    [InlineData(PaymentAttemptState.Canceled, false)]
    [InlineData(PaymentAttemptState.Pending, true)]
    public async Task ReconcileAsync_WhenOnlyEndedPaymentsAreLeft_HasNothingToWaitFor(PaymentAttemptState state, bool waits)
    {
        // Arrange: the invoice asks for the plan only, and the payment was for the one-time part.
        var service = CreateService(new InMemoryPaymentAttemptStore(NewAttempt("onetime", state)), new FakeCheckoutPaymentProvider(ProviderKey, _ => new PaymentVerificationResult { Status = PaymentStatus.Unknown }));

        // Act
        var result = await service.ReconcileAsync(NewSession(), ["plan"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("plan", result.OutstandingObligationIds);
        Assert.Empty(result.FailedObligationIds);
        Assert.Equal(waits, result.HasAttempts);
    }

    private static CheckoutReconciliationService CreateService(
        IPaymentAttemptStore store,
        params ICheckoutPaymentProvider[] providers)
    {
        var resolver = new CheckoutPaymentProviderResolver(providers);

        return new CheckoutReconciliationService(store, resolver, new TestClock(DateTime.UtcNow), NullLogger<CheckoutReconciliationService>.Instance);
    }

    private static PaymentAttempt NewAttempt(string obligationId, PaymentAttemptState state)
        => new()
        {
            ItemId = "attempt-" + obligationId,
            SessionId = SessionId,
            ProviderKey = ProviderKey,
            ObligationId = obligationId,
            IdempotencyKey = "idem-" + obligationId,
            ExpectedAmount = 42m,
            Currency = "USD",
            State = state,
        };

    private static CheckoutSession NewSession()
        => new()
        {
            SessionId = SessionId,
            ReferenceType = "test",
            Currency = "USD",
        };
}
