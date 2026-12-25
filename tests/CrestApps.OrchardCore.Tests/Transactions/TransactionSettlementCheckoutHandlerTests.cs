using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.PayLater.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Transactions;

public sealed class TransactionSettlementCheckoutHandlerTests
{
    private static readonly DateTime _now = new(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ActivatingAsync_AddsOutstandingBalanceAsBillingItem()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var handler = CreateHandler(store);

        var session = new CheckoutSession
        {
            SessionId = "settlement-1",
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            Status = CheckoutSessionStatus.Pending,
        };

        // Act
        await handler.ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert
        var step = Assert.Single(session.Steps);
        var billingItem = Assert.Single(step.BillingItems);
        Assert.Equal(transaction.ItemId, billingItem.ItemId);
        Assert.Equal(transaction.OutstandingAmount, billingItem.Amount);
        Assert.Equal("USD", session.Currency);

        // The step asks the payer nothing, so the checkout opens straight on the payment.
        Assert.False(step.CollectData);
        Assert.True(step.Conceal);
    }

    [Fact]
    public async Task InitializingAsync_HidesTheBalanceStepAgainWhenTheSessionIsLoaded()
    {
        // Arrange: concealment is not stored, so a reloaded session has the step visible again.
        var handler = CreateHandler(new FakeTransactionStore(CreateOutstandingTransaction()));
        var session = new CheckoutSession { SessionId = "settlement-1" };
        session.Steps.Add(new CheckoutFlowStep { Key = "TransactionSettlement", Conceal = false });

        // Act
        await handler.InitializingAsync(new CheckoutFlowInitializingContext(new CheckoutFlow(session)));

        // Assert
        Assert.True(Assert.Single(session.Steps).Conceal);
    }

    [Fact]
    public async Task CompletedAsync_SettlesAgainstConfirmedPaymentAmount()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 100m,
            ConfirmedTaxAmount = 8m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.Paid, stored.Status);
        Assert.Equal(108m, stored.AmountPaid);
        Assert.Equal(TransactionsConstants.SettlementMethods.Online, stored.SettlementMethod);
        Assert.Equal("settlement-1", stored.SettlementReference);
        Assert.False(string.IsNullOrEmpty(stored.PaymentAttemptId));
        Assert.Contains(stored.Events, e => e.Type == TransactionEventType.PaymentRecorded);
    }

    [Fact]
    public async Task CompletedAsync_LeavesTransactionUnsettledWhenNoConfirmedAttemptExists()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Pending,
            ConfirmedAmount = 0m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.Outstanding, stored.Status);
        Assert.Equal(0m, stored.AmountPaid);
        Assert.Null(stored.PaymentAttemptId);
    }

    [Fact]
    public async Task CompletedAsync_RefusesToSettleWhenCurrencyDiffers()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "EUR",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 100m,
            ConfirmedTaxAmount = 8m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.Outstanding, stored.Status);
        Assert.Equal(0m, stored.AmountPaid);
    }

    [Fact]
    public async Task CompletedAsync_MarksTransactionPartiallyPaidWhenConfirmedAmountIsLower()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 40m,
            ConfirmedTaxAmount = 0m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.PartiallyPaid, stored.Status);
        Assert.Equal(40m, stored.AmountPaid);
        Assert.Null(stored.SettledUtc);
    }

    [Fact]
    public async Task CompletedAsync_IsIdempotentForTheSameSession()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 40m,
            ConfirmedTaxAmount = 0m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(40m, stored.AmountPaid);
        Assert.Single(stored.Events, e => e.Type == TransactionEventType.PaymentRecorded);
    }

    [Fact]
    public async Task CompletedAsync_IgnoresSessionsThatDoNotReferenceATransaction()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var handler = CreateHandler(store);

        var session = new CheckoutSession
        {
            SessionId = "order-1",
            ReferenceType = "order",
            ReferenceId = transaction.ItemId,
            Status = CheckoutSessionStatus.Pending,
        };

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.Outstanding, stored.Status);
    }

    [Fact]
    public async Task CompletedAsync_RefusesToSettleWhenAttemptCurrencyIsMissing()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = null,
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 100m,
            ConfirmedTaxAmount = 8m,
        });

        var handler = CreateHandler(store, attempts);
        var session = CreateSettlementSession(transaction, "settlement-1");

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(TransactionStatus.Outstanding, stored.Status);
        Assert.Equal(0m, stored.AmountPaid);
    }

    [Fact]
    public async Task CompletedAsync_DoesNotDoubleApplyAReplayedPartialPaymentFromAnEarlierSession()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);

        var attempts = new InMemoryPaymentAttemptStore(
            new PaymentAttempt
            {
                ItemId = "attempt-1",
                SessionId = "settlement-1",
                Currency = "USD",
                State = PaymentAttemptState.Succeeded,
                ConfirmedAmount = 40m,
            },
            new PaymentAttempt
            {
                ItemId = "attempt-2",
                SessionId = "settlement-2",
                Currency = "USD",
                State = PaymentAttemptState.Succeeded,
                ConfirmedAmount = 60m,
            });

        var handler = CreateHandler(store, attempts);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-1"))));
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-2"))));

        // A stale replay of the first session arrives after the second session already ran.
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-1"))));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.Equal(100m, stored.AmountPaid);
        Assert.Equal(2, stored.Events.Count(e => e.Type == TransactionEventType.PaymentRecorded));
    }

    /// <summary>
    /// A 100% code on a settlement checkout leaves nothing to collect, so the checkout completes with no payment. The
    /// code is recorded as a discount of the whole balance, which settles the transaction, and only then redeemed.
    /// </summary>
    [Fact]
    public async Task CompletedAsync_AFullCouponOnASettlementCheckout_SettlesTheTransactionAndRedeemsTheCode()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var redeemed = new List<string>();
        var handler = CreateHandler(store, new InMemoryPaymentAttemptStore(), CreateCouponProvider(redeemed));
        var session = CreateCouponSession(transaction, "FREE100", 108m);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        var adjustment = Assert.Single(stored.Events, evt => evt.Type == TransactionEventType.Adjusted);

        Assert.Equal(TransactionStatus.Paid, stored.Status);
        Assert.Equal(108m, stored.AmountAdjusted);
        Assert.Equal(0m, stored.AmountPaid);
        Assert.Equal(0m, stored.OutstandingAmount);
        Assert.Equal(TransactionAdjustmentKind.Discount, adjustment.AdjustmentKind);
        Assert.Equal(108m, adjustment.Amount);
        Assert.Contains("FREE100", adjustment.Reason, StringComparison.Ordinal);
        Assert.Equal(["FREE100"], redeemed);
    }

    /// <summary>
    /// A partial code takes its share off the invoice and the customer pays the rest. The code is recorded as a discount
    /// of exactly what the invoice took off, so the payment settles the transaction in full.
    /// </summary>
    [Fact]
    public async Task CompletedAsync_APartialCouponPlusThePayment_SettlesTheTransactionInFull()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var redeemed = new List<string>();
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 88m,
        });

        var handler = CreateHandler(store, attempts, CreateCouponProvider(redeemed));
        var session = CreateCouponSession(transaction, "TWENTY", 20m);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Paid, stored.Status);
        Assert.Equal(20m, stored.AmountAdjusted);
        Assert.Equal(88m, stored.AmountPaid);
        Assert.Equal(0m, stored.OutstandingAmount);
        Assert.Equal(["TWENTY"], redeemed);
    }

    [Fact]
    public async Task CompletedAsync_APartialCouponWithoutAPayment_RecordsNothingAndKeepsTheCode()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var redeemed = new List<string>();
        var handler = CreateHandler(store, new InMemoryPaymentAttemptStore(), CreateCouponProvider(redeemed));
        var session = CreateCouponSession(transaction, "TWENTY", 20m);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Outstanding, stored.Status);
        Assert.Equal(0m, stored.AmountAdjusted);
        Assert.Empty(redeemed);
    }

    /// <summary>
    /// A code is redeemed only when the transaction is settled. When the gateway confirmed less than the rest, the
    /// transaction still owes money, so the code is not used up.
    /// </summary>
    [Fact]
    public async Task CompletedAsync_APartialCouponWhenLessWasCollected_DoesNotRedeemTheCode()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var redeemed = new List<string>();
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 50m,
        });

        var handler = CreateHandler(store, attempts, CreateCouponProvider(redeemed));
        var session = CreateCouponSession(transaction, "TWENTY", 20m);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(session)));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.PartiallyPaid, stored.Status);
        Assert.Equal(38m, stored.OutstandingAmount);
        Assert.Empty(redeemed);
    }

    [Fact]
    public async Task ActivatingAsync_AcceptsAPromotionCodeAndSaysWhatThePaymentIsFor()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        transaction.Source = "registrations";
        transaction.ReferenceType = "Registration";
        transaction.OwnerId = "customer-1";

        var session = new CheckoutSession
        {
            SessionId = "settlement-1",
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
        };

        // Act
        await CreateHandler(new FakeTransactionStore(transaction)).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert
        Assert.True(session.AcceptsDiscountsOnBalance);
        Assert.True(session.TryGet<CheckoutDiscountScope>(out var scope));
        Assert.Equal("registrations", scope.Source);
        Assert.Equal("Registration", scope.ReferenceType);
        Assert.Equal("customer-1", scope.CustomerId);
    }

    private static CheckoutSession CreateCouponSession(Transaction transaction, string code, decimal discount)
    {
        var session = CreateSettlementSession(transaction, "settlement-1");

        session.SettlesExistingBalance = true;
        session.AcceptsDiscountsOnBalance = true;
        session.Put(new CheckoutInvoice
        {
            Currency = "USD",
            Discounts =
            [
                new DiscountLine
                {
                    ProviderKey = "coupon",
                    Code = code,
                    Description = code,
                    Amount = discount,
                    Target = DiscountTarget.OneTime,
                },
            ],
        });

        return session;
    }

    private static ICheckoutDiscountProvider CreateCouponProvider(List<string> redeemed)
    {
        var provider = new Mock<ICheckoutDiscountProvider>();
        provider.SetupGet(candidate => candidate.Key).Returns("coupon");
        provider
            .Setup(candidate => candidate.RedeemAsync(It.IsAny<CheckoutDiscountRedemptionContext>(), It.IsAny<CancellationToken>()))
            .Callback((CheckoutDiscountRedemptionContext context, CancellationToken _) => redeemed.AddRange(context.Discounts.Select(discount => discount.Code)))
            .Returns(Task.CompletedTask);

        return provider.Object;
    }

    private static CheckoutSession CreateSettlementSession(Transaction transaction, string sessionId)
        => new()
        {
            SessionId = sessionId,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            Status = CheckoutSessionStatus.Pending,
        };

    private static Transaction CreateOutstandingTransaction()
        => new()
        {
            ItemId = "transaction-1",
            Title = "Outstanding order",
            Currency = "USD",
            Amount = 100m,
            TaxAmount = 8m,
            TotalAmount = 108m,
            AmountPaid = 0m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

    [Fact]
    public async Task ActivatingAsync_LeavesTheBalanceOutOfTheTaxDetermination()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var handler = CreateHandler(new FakeTransactionStore(transaction));
        var session = new CheckoutSession
        {
            SessionId = "settlement-1",
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
        };

        // Act
        await handler.ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert
        // The transaction already carries its own tax; settling it must not tax it again.
        Assert.True(Assert.Single(Assert.Single(session.Steps).BillingItems).ExcludeFromTax);
    }

    [Fact]
    public async Task CompletedAsync_TellsThePaymentHandlersWhatWasPaid()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            ItemId = "attempt-9",
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 100m,
            ConfirmedTaxAmount = 8m,
        });

        var recorder = new RecordingPaymentHandler();
        var handler = CreateHandler(store, attempts, recorder);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-1"))));

        // Assert
        var recorded = Assert.Single(recorder.Contexts);

        Assert.Same(transaction, recorded.Transaction);
        Assert.Equal(108m, recorded.Payment.Amount);
        Assert.Equal(TransactionsConstants.SettlementMethods.Online, recorded.Payment.Method);
        Assert.Equal("attempt-9", recorded.Payment.PaymentAttemptId);
        Assert.False(string.IsNullOrEmpty(recorded.Payment.Id));
        Assert.Equal(TransactionEventType.PaymentRecorded, recorded.Payment.Type);
    }

    [Fact]
    public async Task CompletedAsync_AHandlerThatThrows_DoesNotUndoThePayment()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 108m,
        });

        var recorder = new RecordingPaymentHandler();
        var handler = CreateHandler(store, attempts, new ThrowingPaymentHandler(), recorder);

        // Act
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-1"))));

        // Assert
        Assert.Equal(TransactionStatus.Paid, (await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken)).Status);
        Assert.Single(recorder.Contexts);
    }

    [Fact]
    public async Task ActivatingAsync_MarksTheCheckoutAsSettlingAnExistingBalance()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var session = new CheckoutSession
        {
            SessionId = "settlement-1",
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
        };

        // Act
        await CreateHandler(new FakeTransactionStore(transaction)).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert: so a promise to pay later is neither offered nor accepted for it.
        Assert.True(session.SettlesExistingBalance);
    }

    [Fact]
    public async Task CompletedAsync_APromiseToPayLater_DoesNotSettleTheTransaction()
    {
        // Arrange: Pay Later reports its commitment as succeeded, at the expected amount, but collects nothing.
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            SessionId = "settlement-1",
            ProviderKey = PayLaterCheckoutPaymentProvider.ProcessorKey,
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 108m,
        });

        // Act
        await CreateHandler(store, attempts).CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-1"))));

        // Assert
        var stored = await store.FindByIdAsync(transaction.ItemId, TestContext.Current.CancellationToken);
        Assert.NotEqual(TransactionStatus.Paid, stored.Status);
        Assert.Equal(0m, stored.AmountPaid);
    }

    private sealed class RecordingPaymentHandler : ITransactionPaymentHandler
    {
        public List<TransactionPaymentRecordedContext> Contexts { get; } = [];

        public Task PaymentRecordedAsync(TransactionPaymentRecordedContext context, CancellationToken cancellationToken = default)
        {
            Contexts.Add(context);

            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingPaymentHandler : ITransactionPaymentHandler
    {
        public Task PaymentRecordedAsync(TransactionPaymentRecordedContext context, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The receipt could not be sent.");
    }

    [Fact]
    public async Task PaymentGate_ASecondSessionForASettledTransaction_IsRefused()
    {
        // Arrange: two tabs of a pay link each started a checkout for the 108 owed; the first one was paid.
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var handler = CreateHandler(store);
        var second = CreateSettlementSession(transaction, "settlement-2");

        await handler.ActivatingAsync(new CheckoutFlowActivatingContext(second));

        transaction.AmountPaid = 108m;
        transaction.Status = TransactionStatus.Paid;

        var gate = CreateGate(store);
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(second), "test");

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.IsRefused);
    }

    [Fact]
    public async Task PaymentGate_ATransactionStillOwingWhatWasBilled_IsPaid()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var store = new FakeTransactionStore(transaction);
        var handler = CreateHandler(store);
        var session = CreateSettlementSession(transaction, "settlement-1");

        await handler.ActivatingAsync(new CheckoutFlowActivatingContext(session));

        var gate = CreateGate(store);
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(session), "test");

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.IsRefused);
    }

    [Fact]
    public async Task PaymentGate_APartPaymentOfATransactionStillOwingMore_IsPaid()
    {
        // Arrange: the payer asked to pay 40 of the 108 owed.
        var transaction = CreateOutstandingTransaction();

        transaction.AllowPartialPayment = true;
        transaction.MinimumPayment = 20m;

        var store = new FakeTransactionStore(transaction);
        var session = CreateSettlementSession(transaction, "settlement-1");

        session.Put(new CheckoutRequestedAmount { Amount = 40m });

        await CreateHandler(store).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        var gate = CreateGate(store);
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(session), "test");

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.IsRefused);
    }

    [Fact]
    public async Task PaymentGate_APartPaymentOfMoreThanIsStillOwed_IsRefused()
    {
        // Arrange: the payer asked to pay 40, and another payment left only 30 owing meanwhile.
        var transaction = CreateOutstandingTransaction();

        transaction.AllowPartialPayment = true;
        transaction.MinimumPayment = 20m;

        var store = new FakeTransactionStore(transaction);
        var session = CreateSettlementSession(transaction, "settlement-1");

        session.Put(new CheckoutRequestedAmount { Amount = 40m });

        await CreateHandler(store).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        transaction.AmountPaid = 78m;

        var gate = CreateGate(store);
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(session), "test");

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.IsRefused);
    }

    [Fact]
    public async Task CompletedAsync_MoneyCollectedForATransactionAlreadyPaid_IsRecordedAsAPaymentIssue()
    {
        // Arrange: the transaction was settled by another checkout while this one was being paid.
        var transaction = CreateOutstandingTransaction();

        transaction.AmountPaid = 108m;
        transaction.Status = TransactionStatus.Paid;

        var store = new FakeTransactionStore(transaction);
        var attempts = new InMemoryPaymentAttemptStore(new PaymentAttempt
        {
            ItemId = "attempt-2",
            SessionId = "settlement-2",
            Currency = "USD",
            State = PaymentAttemptState.Succeeded,
            ConfirmedAmount = 108m,
        });
        var issues = new List<PaymentIssue>();
        var handler = CreateHandler(store, attempts, discountProvider: null, issues);

        // Act: the completion runs twice, as it does when it is repeated after a failure.
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-2"))));
        await handler.CompletedAsync(new CheckoutFlowCompletedContext(new CheckoutFlow(CreateSettlementSession(transaction, "settlement-2"))));

        // Assert: reported once, on the transaction that owed nothing.
        var issue = Assert.Single(issues);

        Assert.Equal(108m, issue.Amount);
        Assert.Equal(transaction.ItemId, issue.ReferenceId);
    }

    [Fact]
    public async Task ActivatingAsync_WithARequestedAmount_ChargesItWhenTheTransactionTakesPartPayments()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();

        transaction.AllowPartialPayment = true;
        transaction.MinimumPayment = 20m;

        var session = CreateSettlementSession(transaction, "settlement-1");

        session.Put(new CheckoutRequestedAmount { Amount = 40m });

        // Act
        await CreateHandler(new FakeTransactionStore(transaction)).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert
        Assert.Equal(40m, Assert.Single(Assert.Single(session.Steps).BillingItems).Amount);

        // A code is used up only when the balance is settled, so a part payment takes none.
        Assert.False(session.AcceptsDiscountsOnBalance);
    }

    [Fact]
    public async Task ActivatingAsync_WithARequestedAmount_ChargesEverythingWhenTheTransactionTakesNoPartPayments()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();
        var session = CreateSettlementSession(transaction, "settlement-1");

        session.Put(new CheckoutRequestedAmount { Amount = 40m });

        // Act
        await CreateHandler(new FakeTransactionStore(transaction)).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        // Assert
        Assert.Equal(108m, Assert.Single(Assert.Single(session.Steps).BillingItems).Amount);
        Assert.True(session.AcceptsDiscountsOnBalance);
    }

    [Fact]
    public async Task ActivatingAsync_WithARequestedAmountBelowTheSmallestPayment_IsRefused()
    {
        // Arrange
        var transaction = CreateOutstandingTransaction();

        transaction.AllowPartialPayment = true;
        transaction.MinimumPayment = 20m;

        var session = CreateSettlementSession(transaction, "settlement-1");

        session.Put(new CheckoutRequestedAmount { Amount = 5m });

        var context = new CheckoutFlowActivatingContext(session);

        // Act
        await CreateHandler(new FakeTransactionStore(transaction)).ActivatingAsync(context);

        // Assert
        Assert.NotEmpty(context.Errors);
        Assert.Empty(session.Steps);
    }

    private static TransactionSettlementCheckoutHandler CreateHandler(FakeTransactionStore store, InMemoryPaymentAttemptStore attempts = null, params ITransactionPaymentHandler[] paymentHandlers)
        => CreateHandler(store, attempts, discountProvider: null, paymentHandlers);

    private static TransactionSettlementCheckoutHandler CreateHandler(FakeTransactionStore store, InMemoryPaymentAttemptStore attempts, ICheckoutDiscountProvider discountProvider, List<PaymentIssue> issues)
        => CreateHandler(store, attempts, discountProvider, issues, []);

    private static TransactionSettlementCheckoutHandler CreateHandler(
        FakeTransactionStore store,
        InMemoryPaymentAttemptStore attempts,
        ICheckoutDiscountProvider discountProvider,
        params ITransactionPaymentHandler[] paymentHandlers)
        => CreateHandler(store, attempts, discountProvider, issues: null, paymentHandlers);

    // The handler with the transaction commands it records a promotion code through, and the discount provider it
    // redeems the code with once the transaction is settled.
    private static TransactionSettlementCheckoutHandler CreateHandler(
        FakeTransactionStore store,
        InMemoryPaymentAttemptStore attempts,
        ICheckoutDiscountProvider discountProvider,
        List<PaymentIssue> issues,
        ITransactionPaymentHandler[] paymentHandlers)
    {
        var services = new ServiceCollection();

        if (issues is not null)
        {
            var recorder = new Mock<IPaymentIssueRecorder>();

            recorder.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
                .Callback((PaymentIssue issue, CancellationToken _) => issues.Add(issue))
                .ReturnsAsync(true);
            services.AddSingleton(recorder.Object);
        }

        foreach (var paymentHandler in paymentHandlers)
        {
            services.AddSingleton(paymentHandler);
        }

        if (discountProvider is not null)
        {
            services.AddSingleton(discountProvider);
        }

        var manager = TransactionManagerFactory.Create(store);
        var clock = new TestClock(_now);

        services.AddSingleton<ITransactionCommandService>(provider => TransactionCommandServiceFactory.Create(manager, clock, provider));

        var serviceProvider = services.BuildServiceProvider();

        return new(
            manager,
            attempts ?? new InMemoryPaymentAttemptStore(),
            new TransactionSettlementService(
                manager,
                serviceProvider,
                clock,
                NullLogger<TransactionSettlementService>.Instance,
                new PassThroughStringLocalizer<TransactionSettlementService>()),
            new CheckoutPaymentProviderResolver([CreatePayLaterProvider()]),
            serviceProvider,
            NullLogger<TransactionSettlementCheckoutHandler>.Instance,
            new PassThroughStringLocalizer<TransactionSettlementCheckoutHandler>());
    }

    private static TransactionSettlementPaymentGate CreateGate(FakeTransactionStore store)
    {
        var distributedLock = new global::OrchardCore.Locking.LocalLock(NullLogger<global::OrchardCore.Locking.LocalLock>.Instance);

        return new(
            TransactionManagerFactory.Create(store),
            new CrestApps.OrchardCore.Checkout.Core.Services.CheckoutPaymentHoldService(
                new InMemoryPaymentAttemptStore(),
                new CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore(),
                Mock.Of<CrestApps.OrchardCore.Checkout.Services.ICheckoutPaymentReleaseService>(),
                distributedLock,
                new TestClock(_now)),
            distributedLock,
            Mock.Of<global::YesSql.ISession>(),
            new PassThroughStringLocalizer<TransactionSettlementPaymentGate>());
    }

    private static PayLaterCheckoutPaymentProvider CreatePayLaterProvider()
    {
        var hostEnvironment = new Mock<IHostEnvironment>();
        hostEnvironment.SetupGet(environment => environment.EnvironmentName).Returns("Development");

        var siteService = SiteServiceFactory.Create(new CrestApps.OrchardCore.PayLater.Models.PayLaterSettings { Enabled = true });

        return new PayLaterCheckoutPaymentProvider(siteService, new PayLaterDueDateResolver(siteService, Mock.Of<IServiceProvider>()), hostEnvironment.Object, Mock.Of<IStringLocalizer<PayLaterCheckoutPaymentProvider>>());
    }
}
