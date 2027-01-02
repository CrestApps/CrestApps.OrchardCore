using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// An account's budget counts an order that was replaced while its payment may still take the money, and what the store kept
/// of a paid order it canceled.
/// </summary>
public sealed class B2BReplacedOrderBudgetTests
{
    [Theory]
    [InlineData(PaymentAttemptState.Pending, true)]
    [InlineData(PaymentAttemptState.Succeeded, true)]
    [InlineData(PaymentAttemptState.Failed, false)]
    [InlineData(PaymentAttemptState.Canceled, false)]
    public async Task AReplacedOrder_CountsWhileItsPaymentMayStillTakeTheMoney(PaymentAttemptState state, bool counts)
    {
        // Arrange: a payment of the first order began, then the same cart was checked out again.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.Checkout("order-a", "buyer-a", 60m);

        Assert.False((await harness.BeginPaymentAsync(first)).IsRefused);
        await harness.AddAttemptAsync(first, state);
        harness.Cancel("order-a", OrderCancelReason.Replaced);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.Equal(counts, second.IsRefused);
    }

    [Theory]
    [InlineData(CheckoutSessionStatus.Expired)]
    [InlineData(CheckoutSessionStatus.Canceled)]
    [InlineData(CheckoutSessionStatus.Failed)]
    public async Task AReplacedOrder_NoLongerCounts_OnceItsCheckoutEnded(CheckoutSessionStatus ended)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.Checkout("order-a", "buyer-a", 60m);

        Assert.False((await harness.BeginPaymentAsync(first)).IsRefused);
        await harness.AddAttemptAsync(first, PaymentAttemptState.Pending);
        harness.Cancel("order-a", OrderCancelReason.Replaced);
        first.Status = ended;

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.False(second.IsRefused);
    }

    [Fact]
    public async Task AReplacedOrdersPayment_IsCheckedAgainWhenItBegins_AndThenCounts()
    {
        // Arrange: the first order's checkout stayed open when the cart was checked out again.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.Checkout("order-a", "buyer-a", 60m);
        var second = harness.Checkout("order-b", "buyer-a", 60m);

        harness.Cancel("order-a", OrderCancelReason.Replaced);

        // Act
        var firstBegan = await harness.BeginPaymentAsync(first);

        await harness.AddAttemptAsync(first, PaymentAttemptState.Pending);

        var secondBegan = await harness.BeginPaymentAsync(second);

        // Assert
        Assert.False(firstBegan.IsRefused);
        Assert.True(secondBegan.IsRefused);
    }

    [Fact]
    public async Task AnOrderTheStoreCanceled_WhilePaying_DoesntCount()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.Checkout("order-a", "buyer-a", 60m);

        Assert.False((await harness.BeginPaymentAsync(first)).IsRefused);
        await harness.AddAttemptAsync(first, PaymentAttemptState.Pending);
        harness.Cancel("order-a", OrderCancelReason.CanceledByStore);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.False(second.IsRefused);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(60, false)]
    public async Task APaidOrderTheStoreCanceled_CountsForWhatWasNotGivenBack(int refunded, bool secondIsRefused)
    {
        // Arrange: 60 was paid, and 60 more is asked of a budget of 100.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var order = new Order { ItemId = "paid", Status = OrderStatus.Paid, Subtotal = 60m, Total = 60m, PaidUtc = DateTime.UtcNow };

        if (refunded > 0)
        {
            order.Refunds.Add(new OrderRefund { RefundId = "refund-1", Amount = refunded, Currency = "USD" });
        }

        harness.Add(order);
        harness.Cancel("paid", OrderCancelReason.CanceledByStore);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.Equal(secondIsRefused, second.IsRefused);
    }

    [Fact]
    public async Task ADeferredOrderTheStoreCanceledBeforeItWasPaid_DoesntCount()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Add(new Order { ItemId = "owed", Status = OrderStatus.Paid, Subtotal = 60m, Total = 60m, PaidUtc = DateTime.UtcNow, PaymentDeferred = true });
        harness.Cancel("owed", OrderCancelReason.CanceledByStore);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.False(second.IsRefused);
    }

    /// <summary>
    /// What the store kept of a canceled order of 100: the part that never came in, or went back, doesn't count.
    /// </summary>
    [Theory]

    // All of it on the account's terms: unpaid, paid in part, and paid in full before the cancellation.
    [InlineData(100, 0, 0, 0, 0, 0)]
    [InlineData(100, 30, 0, 0, 0, 30)]
    [InlineData(100, 100, 0, 0, 0, 100)]

    // A deposit of 20 and the rest on terms, unpaid.
    [InlineData(80, 0, 0, 0, 0, 20)]

    // 60 on terms, which a refund put back there took off the invoice: the other 40 was kept.
    [InlineData(60, 0, 60, 60, 0, 40)]

    // The store waived or wrote off the invoice, or what was left of it; and gave the deposit back to the card.
    [InlineData(100, 0, 100, 0, 0, 0)]
    [InlineData(100, 30, 70, 0, 0, 30)]
    [InlineData(60, 0, 60, 0, 40, 0)]

    // Everything given back, whether it was paid or still owed.
    [InlineData(80, 0, 80, 80, 20, 0)]
    public async Task ACanceledOrderOnTheAccountsTerms_CountsForWhatWasPaidAndKept(int onTerms, int paidOnTerms, int takenOffTheInvoice, int putBackOnTerms, int refundedToTheCard, int kept)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order
        {
            ItemId = "on-account",
            Status = OrderStatus.Paid,
            Subtotal = 100m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            CheckoutSessionId = "session-1",
            Tenders = [new OrderTender { ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = onTerms }],
            Refunds =
            [
                new OrderRefund { RefundId = "tender:refund-1", Amount = putBackOnTerms, Currency = "USD" },
                new OrderRefund { RefundId = "refund-2", Amount = refundedToTheCard, Currency = "USD" },
            ],
        });
        harness.Cancel("on-account", OrderCancelReason.CanceledByStore);
        harness.TenderHolds.Add(new CheckoutTenderHold { SessionId = "session-1", ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = onTerms, ReturnedAmount = putBackOnTerms });
        harness.Transactions.Add(new Transaction { ItemId = "transaction-1", ReferenceId = "on-account", TotalAmount = onTerms, AmountPaid = paidOnTerms, AmountAdjusted = takenOffTheInvoice, Status = TransactionStatus.Canceled });

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    /// <summary>
    /// 40 from a gift card and 60 on the account's terms: what was put back on the card isn't taken for the invoice's.
    /// </summary>
    [Theory]
    [InlineData(40, 0, 60, 0)]
    [InlineData(40, 0, 0, 0)]
    [InlineData(0, 60, 60, 40)]
    [InlineData(0, 0, 60, 40)]
    public async Task ACanceledOrderPaidByAGiftCardAndOnTerms_CountsForWhatWasKept(int putBackOnTheCard, int putBackOnTerms, int takenOffTheInvoice, int kept)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order
        {
            ItemId = "both",
            Status = OrderStatus.Paid,
            Subtotal = 100m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            CheckoutSessionId = "session-1",
            Tenders = [new OrderTender { ProviderKey = "gift-card", Amount = 40m }, new OrderTender { ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 60m }],
            Refunds = [new OrderRefund { RefundId = "refund-1", Amount = putBackOnTheCard + putBackOnTerms, Currency = "USD" }],
        });
        harness.Cancel("both", OrderCancelReason.CanceledByStore);
        harness.TenderHolds.Add(new CheckoutTenderHold { SessionId = "session-1", ProviderKey = "gift-card", Amount = 40m, ReturnedAmount = putBackOnTheCard });
        harness.TenderHolds.Add(new CheckoutTenderHold { SessionId = "session-1", ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 60m, ReturnedAmount = putBackOnTerms });
        harness.Transactions.Add(new Transaction { ItemId = "transaction-2", ReferenceId = "both", TotalAmount = 60m, AmountAdjusted = takenOffTheInvoice, Status = TransactionStatus.Canceled });

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    [Theory]
    [InlineData("lost", true, 100, 0, 0)]
    [InlineData("lost", true, 60, 0, 40)]
    [InlineData("lost", true, 60, 40, 0)]
    [InlineData("won", true, 100, 0, 100)]
    [InlineData("needs_response", false, 100, 0, 100)]
    public async Task ACanceledOrderWhosePaymentWasDisputed_CountsForWhatTheStoreKept(string status, bool isClosed, int disputed, int refunded, int kept)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order
        {
            ItemId = "disputed",
            Status = OrderStatus.Paid,
            Subtotal = 100m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            Disputes = [new OrderDispute { Status = status, IsClosed = isClosed, Amount = disputed, Currency = "USD" }],
            Refunds = [new OrderRefund { RefundId = "refund-1", Amount = refunded, Currency = "USD" }],
        });
        harness.Cancel("disputed", OrderCancelReason.CanceledByStore);

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    /// <summary>
    /// A bank returned 30 of a canceled order of 100: what other payments brought, and what was paid again, counts.
    /// </summary>
    [Theory]
    [InlineData(false, 0, 70)]
    [InlineData(true, 0, 70)]
    [InlineData(true, 30, 100)]

    // The ledger has it for the invoice another module made of the order.
    [InlineData(true, 0, 70, true)]
    [InlineData(true, 30, 100, true)]
    public async Task ACanceledOrderWhosePaymentTheBankReturned_CountsForTheRest(bool inTheLedger, int paidAgain, int kept, bool isOnAnInvoice = false)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order { ItemId = "returned", Status = OrderStatus.Paid, Subtotal = 100m, Total = 100m, PaidUtc = DateTime.UtcNow, CheckoutSessionId = "session-1", ReturnedPaymentAttemptIds = ["attempt-1"] });
        harness.Cancel("returned", OrderCancelReason.CanceledByStore);
        await harness.AddReturnedPaymentAsync("attempt-1", 30m);

        if (inTheLedger)
        {
            harness.Transactions.Add(new Transaction
            {
                ItemId = "transaction-returned",
                ReferenceId = isOnAnInvoice ? "invoice-1" : "returned",
                CheckoutSessionId = "session-1",
                TotalAmount = 100m,
                AmountPaid = 70m + paidAgain,
                Events = [new TransactionEvent { PaymentAttemptId = "attempt-1" }],
            });
        }

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(40, 0, 40)]
    [InlineData(100, 0, 100)]
    [InlineData(100, 30, 70)]
    public async Task ACanceledOrderPaidByAnInstallmentPlan_CountsForWhatThePlanCollected(int collected, int refunded, int kept)
    {
        // Arrange: a plan replaced what the order owed on the account's terms.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order
        {
            ItemId = "plan",
            Status = OrderStatus.Paid,
            Subtotal = 100m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            CheckoutSessionId = "session-1",
            Tenders = [new OrderTender { ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 100m }],
        });
        harness.Cancel("plan", OrderCancelReason.CanceledByStore);
        harness.Transactions.Add(new Transaction { ItemId = "transaction-3", ReferenceId = "plan", TotalAmount = 100m, Status = TransactionStatus.Canceled });
        harness.Transactions.Add(new Transaction { ItemId = "transaction-4", ReferenceId = "plan-1", ParentReferenceId = "plan", TotalAmount = 50m, AmountPaid = Math.Min(collected, 50), AmountRefunded = refunded });
        harness.Transactions.Add(new Transaction { ItemId = "transaction-5", ReferenceId = "plan-1", ParentReferenceId = "plan", TotalAmount = 50m, AmountPaid = Math.Max(0, collected - 50) });

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    /// <summary>
    /// A code of 20 made an invoice of 120 an order of 100, half of it on the account's terms: the credit the invoice got for it
    /// isn't taken off twice, and what was written off is.
    /// </summary>
    [Theory]
    [InlineData(TransactionAdjustmentKind.Credit, 100)]
    [InlineData(TransactionAdjustmentKind.WriteOff, 80)]
    public async Task ACreditOnTheInvoiceOfACanceledOrder_IsntTakenOffTwice(TransactionAdjustmentKind kind, int kept)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order
        {
            ItemId = "invoiced",
            Status = OrderStatus.Paid,
            Subtotal = 120m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            CheckoutSessionId = "session-1",
            Tenders = [new OrderTender { ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 50m }],
        });
        harness.Cancel("invoiced", OrderCancelReason.CanceledByStore);
        harness.TenderHolds.Add(new CheckoutTenderHold { SessionId = "session-1", ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 50m });
        harness.Transactions.Add(new Transaction
        {
            ItemId = "of-the-invoice",
            ReferenceType = "Invoice",
            ReferenceId = "invoice-1",
            CheckoutSessionId = "session-1",
            TotalAmount = 120m,
            AmountPaid = 100m,
            AmountAdjusted = 20m,
            Events = [new TransactionEvent { Type = TransactionEventType.Adjusted, AdjustmentKind = kind, Amount = 20m }],
        });

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(kept, spent.Amount);
    }

    [Fact]
    public async Task ACanceledOrderPaidLater_CountsForWhatCameIn()
    {
        // Arrange: 100 was promised, and 40 had come in when the store canceled it.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 1000m);

        harness.Add(new Order { ItemId = "later", Status = OrderStatus.Paid, Subtotal = 100m, Total = 100m, PaidUtc = DateTime.UtcNow, PaymentDeferred = true });
        harness.Cancel("later", OrderCancelReason.CanceledByStore);
        harness.Transactions.Add(new Transaction { ItemId = "transaction-6", ReferenceId = "later", TotalAmount = 100m, AmountPaid = 40m });

        // The next cycle of a plan the order started, which isn't owed for it.
        harness.Transactions.Add(new Transaction { ItemId = "transaction-7", ReferenceId = "later", TotalAmount = 100m, Recurrence = new TransactionRecurrence { CycleNumber = 2 } });

        // Act
        var spent = await harness.GetSpentAsync();

        // Assert
        Assert.Equal(40m, spent.Amount);
    }

    [Fact]
    public async Task AnApprovedOrderThatWasReplaced_IsCheckedAgainWhenItIsPaid()
    {
        // Arrange: an order past the budget was approved, and then its cart was checked out again with less in it.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var approved = harness.Checkout("order-a", "buyer-a", 150m);

        harness.Order("order-a").Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 150m, Currency = "USD", RequestedUtc = DateTime.UtcNow };
        harness.Cancel("order-a", OrderCancelReason.Replaced);

        // Act
        var newer = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));
        var replaced = await harness.BeginPaymentAsync(approved);
        var problems = await harness.Step.SaveAsync(approved, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert: nobody is asked to approve an order that was replaced.
        Assert.False(newer.IsRefused);
        Assert.True(replaced.IsRefused);
        Assert.Contains("Pay the newer order instead", replaced.ErrorMessage);
        Assert.Contains("Pay the newer order instead", problems["approval"]);
        Assert.Equal(OrderApprovalStatus.Approved, harness.Order("order-a").Approval.Status);
    }
}
