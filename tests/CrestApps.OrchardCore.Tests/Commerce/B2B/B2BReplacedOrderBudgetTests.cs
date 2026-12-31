using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Checkout;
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

    [Fact]
    public async Task ACanceledOrderWhosePaymentTheBankReturned_DoesntCount()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Add(new Order { ItemId = "returned", Status = OrderStatus.Paid, Subtotal = 60m, Total = 60m, PaidUtc = DateTime.UtcNow, ReturnedPaymentAttemptIds = ["attempt-1"] });
        harness.Cancel("returned", OrderCancelReason.CanceledByStore);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.False(second.IsRefused);
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public async Task ACanceledOrderOnTheAccountsTerms_CountsForItsDeposit(int deposit, bool fits)
    {
        // Arrange: 100 in all, whose rest was put on account; 60 more is asked of a budget of 100.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Add(new Order
        {
            ItemId = "on-account",
            Status = OrderStatus.Paid,
            Subtotal = 100m,
            Total = 100m,
            PaidUtc = DateTime.UtcNow,
            Tenders = [new OrderTender { ProviderKey = B2BAccountsConstants.TermsTenderKey, Amount = 100m - deposit }],
        });
        harness.Cancel("on-account", OrderCancelReason.CanceledByStore);

        // Act
        var second = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-a", 60m));

        // Assert
        Assert.Equal(fits, !second.IsRefused);
    }
}
