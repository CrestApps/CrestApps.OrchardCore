using CrestApps.Core;
using CrestApps.OrchardCore.Accounts.B2B.Handlers;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// An order's own account and the buyer who placed it decide its limits, whoever pays it.
/// </summary>
public sealed class B2BOrderAccountTests
{
    private const string AccountId = "account-1";

    [Fact]
    public async Task AnOrderPaidByItsLink_HasItsBuyersOrderLimit()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }]);
        var over = harness.CheckoutBy("over", "buyer-a", 60m, payerId: null);
        var within = harness.CheckoutBy("within", "buyer-a", 50m, payerId: null);

        // Act
        var refused = await harness.BeginPaymentAsync(over);
        var accepted = await harness.BeginPaymentAsync(within);

        // Assert
        Assert.True(refused.IsRefused);
        Assert.False(accepted.IsRefused);
    }

    [Fact]
    public async Task AnOrderPaidByItsLink_CountsAgainstItsAccountsBudget()
    {
        // Arrange: a budget of 100, and two orders of 60.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);
        var second = harness.CheckoutBy("order-b", "buyer-b", 60m, payerId: null);

        // Act
        var accepted = await harness.BeginPaymentAsync(first);
        var refused = await harness.BeginPaymentAsync(second);

        // Assert
        Assert.False(accepted.IsRefused);
        Assert.Equal(first.SessionId, harness.Order("order-a").BudgetHold?.CheckoutSessionId);
        Assert.True(refused.IsRefused);
    }

    [Fact]
    public async Task AnOrderWithoutAnAccount_BelongsToItsBuyersAccount_AndCountsForIt()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var first = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        harness.Order("order-a").AccountId = null;

        // Act
        var accepted = await harness.BeginPaymentAsync(first);
        var refused = await harness.BeginPaymentAsync(harness.CheckoutBy("order-b", "buyer-b", 60m, payerId: null));

        // Assert
        Assert.False(accepted.IsRefused);
        Assert.Equal(AccountId, harness.Order("order-a").AccountId);
        Assert.True(refused.IsRefused);
    }

    [Fact]
    public async Task AnOrderPaidByItsLink_HasTheAccountsStep_WhichTellsNothingOfItsFigures()
    {
        // Arrange
        var harness = new B2BOrderHarness(part =>
        {
            part.MonthlyBudget = 100m;
            part.Terms = new AccountTerms { RequirePurchaseOrder = true };
        });
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: null);

        // Act
        var account = await harness.Step.GetB2BAccountAsync(session, TestContext.Current.CancellationToken);
        var (_, reason) = await harness.Step.GetApprovalAsync(session, TestContext.Current.CancellationToken);
        var problems = await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);
        var refused = await harness.BeginPaymentAsync(session);

        // Assert: the payer isn't one of the account's buyers, so they aren't told its budget or asked for its number.
        Assert.Equal(AccountId, account?.AccountId);
        Assert.Contains("Fabrikam Ltd", reason);
        Assert.DoesNotContain("100", reason);
        Assert.Equal(["approval"], problems.Keys);
        Assert.DoesNotContain("100", problems["approval"]);
        Assert.DoesNotContain("100", refused.ErrorMessage);

        // The account's admins are told why.
        Assert.Contains("monthly budget", harness.Order("order-a").Approval?.Reason);
        Assert.DoesNotContain("ana", harness.Order("order-a").Approval.RequestedBy);
    }

    [Fact]
    public async Task AnApprovedOrder_IsPaidByItsLink()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: null);

        harness.Order("order-a").Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 160m, Currency = "USD", RequestedUtc = DateTime.UtcNow };

        // Act
        var accepted = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.False(accepted.IsRefused);
    }

    [Theory]
    [InlineData("stranger")]
    [InlineData("other-buyer")]
    [InlineData("buyer-b")]
    public async Task AnOrder_KeepsItsOwnAccountsLimits_WhoeverIsSignedInToPayIt(string payerId)
    {
        // Arrange: buyer-b and other-buyer, of another account, have no limit of their own.
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }]);

        // Act
        var refused = await harness.BeginPaymentAsync(harness.CheckoutBy("order-a", "buyer-a", 60m, payerId));

        // Assert
        Assert.True(refused.IsRefused);
    }

    [Fact]
    public async Task AnAdminOfTheAccount_PaysABuyersOrder_WithoutAnApproval()
    {
        // Arrange
        var harness = new B2BOrderHarness(part =>
        {
            part.MonthlyBudget = 100m;
            part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }];
        });

        // Act
        var accepted = await harness.BeginPaymentAsync(harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: "admin-1"));

        // Assert
        Assert.False(accepted.IsRefused);
    }

    [Fact]
    public async Task AnOrderOfAnAccountThatNoLongerBuysAsABusiness_HasNoLimits()
    {
        // Arrange
        var harness = new B2BOrderHarness(part =>
        {
            part.Enabled = false;
            part.MonthlyBudget = 100m;
        });
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: null);

        // Act
        var accepted = await harness.BeginPaymentAsync(session);

        // Assert: not those of a payer who buys for another account either, whose admins couldn't approve it.
        Assert.Null(await harness.Step.GetB2BAccountAsync(session, TestContext.Current.CancellationToken));
        Assert.Null(await harness.Step.GetB2BAccountAsync(harness.CheckoutBy("order-b", "other-buyer", 60m, payerId: "other-buyer"), TestContext.Current.CancellationToken));
        Assert.False(accepted.IsRefused);
    }

    [Fact]
    public async Task SomeoneElseWhoPaysTheOrder_NeedntKnowItsNumber_AndKeepsTheOneItHas()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.Terms = new AccountTerms { RequirePurchaseOrder = true });
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        harness.Order("order-a").PurchaseOrderNumber = "PO-7";

        // Act
        var problems = await harness.Step.SaveAsync(session, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(problems);
        Assert.Equal("PO-7", harness.Order("order-a").PurchaseOrderNumber);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("buyer-a", false)]
    public async Task TheAccountsStep_StartsDone_ForSomeoneElseWhoPays(string payerId, bool startsDone)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId);

        // Act
        await harness.ActivateAsync(session);

        // Assert
        Assert.Contains(session.Steps, step => step.Key == B2BCheckoutStepService.StepKey);
        Assert.Equal(startsDone, session.SavedSteps[B2BCheckoutStepService.StepKey] is not null);
    }

    [Fact]
    public async Task ASaleAtARegister_HasNoAccountsStep_EvenForAnAccountsOrder()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 160m);

        harness.Order("order-a").Channel = OrderChannels.PointOfSale;

        // Act
        await harness.ActivateAsync(session);

        // Assert
        Assert.DoesNotContain(session.Steps, step => step.Key == B2BCheckoutStepService.StepKey);
        Assert.False((await harness.BeginPaymentAsync(session)).IsRefused);
    }

    [Fact]
    public async Task AColleagueWhoPays_IsntToldTheBuyersLimit_AndTheAdminsAreToldWhoseItIs()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }]);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: "buyer-b");

        // Act
        var (_, reason) = await harness.Step.GetApprovalAsync(session, TestContext.Current.CancellationToken);
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("50", reason);
        Assert.Contains("ana's order limit of $50", harness.Order("order-a").Approval.Reason);
        Assert.Equal("ben", harness.Order("order-a").Approval.RequestedBy);
    }

    [Theory]
    [InlineData("buyer-a", false)]
    [InlineData("someone-who-left", true)]
    public async Task TheReasonOfAnApproval_IsKeptFromABuyerTheAccountDoesntHave(string buyerId, bool hidden)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId, 160m, payerId: null);

        // Act
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(hidden, harness.Order("order-a").Approval.HidesReasonFromBuyer);
    }

    [Fact]
    public async Task ACheckoutWithoutTheStep_GetsIt_WhenItsPaymentNeedsApproval()
    {
        // Arrange: a checkout opened before the order was the account's.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: null);

        // Act
        var first = await harness.BeginPaymentAsync(session);
        var second = await harness.BeginPaymentAsync(session);

        // Assert: the checkout is saved with the step, once.
        Assert.True(first.IsRefused);
        Assert.True(first.CheckoutChanged);
        Assert.Single(session.Steps, step => step.Key == B2BCheckoutStepService.StepKey);
        Assert.True(second.IsRefused);
        Assert.False(second.CheckoutChanged);
    }

    [Fact]
    public async Task ANumberTheBuyerChanged_StaysWhenSomeoneElsePays()
    {
        // Arrange: the checkout was opened when the order had another number.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        harness.Order("order-a").PurchaseOrderNumber = "PO-7";
        await harness.ActivateAsync(session);
        harness.Order("order-a").PurchaseOrderNumber = "PO-8";

        // Act
        await harness.CompleteAsync(session);
        var untouched = harness.Order("order-a").PurchaseOrderNumber;
        await harness.Step.SaveAsync(session, "PO-9", TestContext.Current.CancellationToken);
        await harness.CompleteAsync(session);

        // Assert
        Assert.Equal("PO-8", untouched);
        Assert.Equal("PO-8", harness.Order("order-a").PurchaseOrderNumber);
    }

    [Fact]
    public async Task ANumberSomeoneElseGives_IsKeptOnAnOrderWithoutOne()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        // Act
        await harness.Step.SaveAsync(session, "PO-9", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("PO-9", harness.Order("order-a").PurchaseOrderNumber);
    }

    [Theory]
    [InlineData("buyer-a", OrderStatus.Paid)]
    [InlineData("buyer-a", OrderStatus.Canceled)]
    [InlineData(null, OrderStatus.Paid)]
    [InlineData(null, OrderStatus.Canceled)]
    public async Task AnOrderThatWasPaidOrCanceled_StaysAsItIs_WhenItsStepIsSavedInAnotherCheckout(string payerId, OrderStatus status)
    {
        // Arrange: the order's link was opened twice.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Checkout("order-a", "buyer-a", 60m);

        var second = harness.CheckoutAgain("order-a", 60m, payerId, sessionId: "session-second");
        var order = harness.Order("order-a");

        order.Status = status;
        order.AccountId = null;

        // Act
        var problems = await harness.Step.SaveAsync(second, "PO-2", TestContext.Current.CancellationToken);

        await harness.CompleteAsync(second);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(((string)null, (string)null), (order.PurchaseOrderNumber, order.AccountId));
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, "session-second", "PO-2")]
    [InlineData(OrderStatus.Paid, "session-second", "PO-2")]
    [InlineData(OrderStatus.Paid, "session-order-a", "PO-1")]
    [InlineData(OrderStatus.Canceled, "session-second", "PO-1")]
    public async Task ACompletedCheckout_PutsItsNumberOnTheOrder_OnlyWhenItPaidIt(OrderStatus status, string paidBySessionId, string expected)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Checkout("order-a", "buyer-a", 60m);

        var second = harness.CheckoutAgain("order-a", 60m, "buyer-a", sessionId: "session-second");
        var order = harness.Order("order-a");

        await harness.Step.SaveAsync(second, "PO-2", TestContext.Current.CancellationToken);
        order.PurchaseOrderNumber = "PO-1";
        order.Status = status;
        order.CheckoutSessionId = paidBySessionId;

        // Act
        await harness.CompleteAsync(second);

        // Assert
        Assert.Equal(expected, order.PurchaseOrderNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("stranger")]
    [InlineData("other-buyer")]
    public async Task AnApprovedOrder_KeepsItsApproval_WhenSomeoneElseWouldPayMore(string payerId)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var own = harness.Checkout("order-a", "buyer-a", 160m);
        var order = harness.Order("order-a");

        await harness.Step.SaveAsync(own, null, requestApproval: true, TestContext.Current.CancellationToken);
        await harness.DecideAsync(order, approve: true, "admin", null, TestContext.Current.CancellationToken);

        var another = harness.CheckoutAgain("order-a", 200m, payerId, sessionId: "session-another");

        // Act
        var problems = await harness.Step.SaveAsync(another, null, requestApproval: true, TestContext.Current.CancellationToken);
        var refused = await harness.BeginPaymentAsync(another);

        await harness.Step.SaveAsync(own, null, TestContext.Current.CancellationToken);

        var accepted = await harness.BeginPaymentAsync(own);

        // Assert
        Assert.Contains("approved this order for another total", problems["approval"]);
        Assert.Contains("approved this order for another total", refused.ErrorMessage);
        Assert.Equal((OrderApprovalStatus.Approved, 160m), (order.Approval.Status, order.Approval.Amount));
        Assert.False(accepted.IsRefused);
    }

    [Theory]
    [InlineData("buyer-a")]
    [InlineData("buyer-b")]
    public async Task ABuyerOfTheAccount_AsksAgain_WhenAnApprovedOrderComesToMore(string payerId)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 200m, payerId);
        var order = harness.Order("order-a");

        order.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 160m, Currency = "USD", RequestedUtc = DateTime.UtcNow };

        // Act
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((OrderApprovalStatus.Pending, 200m), (order.Approval.Status, order.Approval.Amount));
    }

    [Fact]
    public async Task ACheckoutGivenToABuyerLater_IsTheirAccounts_WithItsStepAndItsBudget()
    {
        // Arrange: a shopping agent started it for nobody, and the buyer who continued it is signed in.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: null, 60m, payerId: null);

        harness.Order("order-a").AccountId = null;
        await harness.ActivateAsync(session);
        Assert.Empty(session.Steps);

        session.OwnerId = "buyer-a";
        harness.Order("order-a").UserId = "buyer-a";

        // Act
        await harness.LoadAsync(session);
        await harness.LoadAsync(session);

        var problems = await harness.Step.SaveAsync(session, null, TestContext.Current.CancellationToken);
        var accepted = await harness.BeginPaymentAsync(session);
        var next = await harness.BeginPaymentAsync(harness.Checkout("order-b", "buyer-b", 60m));

        // Assert
        Assert.Single(session.Steps, step => step.Key == B2BCheckoutStepService.StepKey);
        Assert.Empty(problems);
        Assert.False(accepted.IsRefused);
        Assert.Equal(AccountId, harness.Order("order-a").AccountId);
        Assert.True(next.IsRefused);
    }

    [Fact]
    public async Task ACheckoutThatIsNotOfAnOrder_GetsNoStep_WithoutReadingItsPayments()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 60m);
        var attempts = new Mock<IPaymentAttemptStore>(MockBehavior.Strict);

        session.ReferenceType = "Booking";

        // Act
        await new B2BCheckoutHandler(harness.Step, Mock.Of<IOrderStore>(), attempts.Object).InitializingAsync(new CheckoutFlowInitializingContext(new CheckoutFlow(session)));

        // Assert
        Assert.Empty(session.Steps);
        attempts.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(CheckoutSessionStatus.Pending, null, true)]

    // A payment that was declined, and the page opened again.
    [InlineData(CheckoutSessionStatus.AwaitingProvider, PaymentAttemptState.Failed, true)]

    // One that is under way, was taken, or that the provider didn't answer about, whatever the checkout's status says.
    [InlineData(CheckoutSessionStatus.AwaitingProvider, PaymentAttemptState.Pending, false)]
    [InlineData(CheckoutSessionStatus.PaymentPending, PaymentAttemptState.Succeeded, false)]
    [InlineData(CheckoutSessionStatus.Pending, PaymentAttemptState.Created, false)]
    [InlineData(CheckoutSessionStatus.Completed, PaymentAttemptState.Succeeded, false)]
    public async Task ACheckoutABuyerTookOver_GetsTheStep_UnlessItMayStillBePaid(CheckoutSessionStatus status, PaymentAttemptState? payment, bool getsStep)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: "buyer-a", 60m, payerId: "buyer-a");

        session.Status = status;

        if (payment is { } state)
        {
            await harness.AddAttemptAsync(session, state);
        }

        // Act
        await harness.LoadAsync(session);

        // Assert
        Assert.Equal(getsStep, B2BCheckoutStepService.HasStep(session));
    }

    [Fact]
    public async Task ACheckoutABuyerTookOver_HasTheStep_WhenItIsSaved()
    {
        // Arrange: each request reads the checkout again, and one that saves or pays holds its lock.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: "buyer-a", 60m, payerId: "buyer-a");

        // Act
        await harness.LoadLockedAsync(session);

        // Assert
        Assert.True(B2BCheckoutStepService.IsUnfinished(session));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("PO-7", false)]
    public async Task ABuyerPays_OnlyWithTheNumberTheirAccountNeeds(string number, bool refused)
    {
        // Arrange: an assistant began a payment of it that may still go through, so it got no step as its buyer opened it.
        var harness = new B2BOrderHarness(part => part.Terms = new AccountTerms { RequirePurchaseOrder = true });
        var session = harness.CheckoutBy("order-a", buyerId: "buyer-a", 60m, payerId: "buyer-a");

        harness.Order("order-a").PurchaseOrderNumber = number;
        await harness.AddAttemptAsync(session, PaymentAttemptState.Pending);
        await harness.LoadAsync(session);

        // Act
        var first = await harness.BeginPaymentAsync(session);
        var second = await harness.BeginPaymentAsync(session);

        // Assert: the checkout has the step to give it in, which doesn't keep the payment under way from completing.
        Assert.Equal(refused, first.IsRefused);
        Assert.Equal(refused, first.CheckoutChanged);
        Assert.Equal(refused, second.IsRefused);
        Assert.Equal(refused, B2BCheckoutStepService.HasStep(session));
        Assert.False(B2BCheckoutStepService.IsUnfinished(session));

        // Act
        await harness.Step.SaveAsync(session, "PO-8", TestContext.Current.CancellationToken);

        // Assert
        Assert.False((await harness.BeginPaymentAsync(session)).IsRefused);
    }

    [Theory]
    [InlineData("stranger")]
    [InlineData(null)]
    public async Task ACheckoutNoBuyerTookOver_GetsNoStep(string ownerId)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: null, 60m, payerId: ownerId);

        harness.Order("order-a").AccountId = null;

        // Act
        await harness.LoadAsync(session);

        // Assert
        Assert.Empty(session.Steps);
    }

    [Fact]
    public async Task AnOrderOfAnAccountWithoutABudget_IsTheAccountsOnceItIsPaid()
    {
        // Arrange: made before its buyer bought for the account.
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 100m }]);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        harness.Order("order-a").AccountId = null;

        // Act
        var accepted = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.False(accepted.IsRefused);
        Assert.Equal(AccountId, harness.Order("order-a").AccountId);
    }

    /// <summary>
    /// An order placed for no account, opened from its link by someone who buys for one, is that account's only once they paid
    /// it: who it was for pays it as before when they left, and what hears of that payment finds no account on it.
    /// </summary>
    [Theory]
    [InlineData("stranger", 100)]
    [InlineData(null, 100)]
    [InlineData("stranger", null)]
    public async Task AnOrderPlacedForNoAccount_IsntThePayersAccounts_WhenSomeoneElsePaysIt(string placedBy, int? budget)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = budget);
        var left = harness.CheckoutBy("order-a", placedBy, 60m, payerId: "buyer-a");

        harness.Order("order-a").AccountId = null;

        // Act 1: a buyer of the account fills in the step, begins to pay, and is declined.
        await harness.ActivateAsync(left);
        await harness.Step.SaveAsync(left, null, TestContext.Current.CancellationToken);

        var saved = harness.Order("order-a").AccountId;
        var begun = await harness.BeginPaymentAsync(left);
        var whilePaying = harness.Order("order-a").AccountId;

        await harness.AddAttemptAsync(left, PaymentAttemptState.Failed);

        // Act 2: who the order was for pays it. It is worth more than the account's budget by now.
        var paid = harness.CheckoutAgain("order-a", 160m, placedBy);

        await harness.ActivateAsync(paid);
        var accepted = await harness.BeginPaymentAsync(paid);
        harness.Order("order-a").LeaveAccountPaidByAnother();

        // Assert
        Assert.Null(saved);
        Assert.False(begun.IsRefused);
        Assert.Equal(AccountId, whilePaying);
        Assert.Empty(paid.Steps);
        Assert.False(accepted.IsRefused);
        Assert.Null(harness.Order("order-a").AccountId);
        Assert.Null(harness.Order("order-a").BudgetHold);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(null)]
    public async Task AnOrderPlacedForNoAccount_IsThePayersAccounts_WhenTheyPayIt(int? budget)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = budget);
        var session = harness.CheckoutBy("order-a", "stranger", 60m, payerId: "buyer-a");

        harness.Order("order-a").AccountId = null;

        // Act
        await harness.BeginPaymentAsync(session);

        var order = harness.Order("order-a");
        order.PaidUtc = DateTime.UtcNow;
        order.Status = OrderStatus.Paid;
        await harness.CompleteAsync(session);

        // Assert: and it stays theirs.
        Assert.Equal(AccountId, order.AccountId);
        Assert.False(B2BAccountService.Release(order, account: null));
        Assert.Equal(60m, (await harness.GetSpentAsync()).Amount);
    }

    /// <summary>
    /// An account asked to approve an order the store sent to someone else answers for its own buyer only.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOrderSentToSomeoneElse_StaysTheirs_WhateverThePayersAccountDecides(bool approve)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var asked = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        order.Invoice = new OrderInvoice { SentUtc = DateTime.UtcNow };

        // Act
        await harness.Step.SaveAsync(asked, null, requestApproval: true, TestContext.Current.CancellationToken);

        var waiting = (order.AccountId, order.Approval.Status);

        // Its own buyer isn't waiting for it: the pay link still opens the checkout.
        Assert.True(QuoteService.CanPay(order, DateTime.UtcNow));

        await harness.DecideAsync(order, approve, "admin", null, TestContext.Current.CancellationToken);
        Assert.True(QuoteService.CanPay(order, DateTime.UtcNow));

        var byWhoAsked = await harness.BeginPaymentAsync(asked);
        var byWhoItWasFor = await harness.BeginPaymentAsync(harness.CheckoutAgain("order-a", 160m, "stranger"));
        order.LeaveAccountPaidByAnother();

        // Assert
        Assert.Equal((AccountId, OrderApprovalStatus.Pending), waiting);
        Assert.Equal(approve, !byWhoAsked.IsRefused);
        Assert.False(byWhoItWasFor.IsRefused);
        Assert.Null(order.AccountId);
        Assert.Null(order.Approval);
        Assert.NotNull(order.Invoice);
        harness.OrderService.Verify(service => service.CancelAsync(order, It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnApproval_StaysWhenSomeoneElsesPaymentOfTheOrderIsDeclined()
    {
        // Arrange: a buyer's account approved that they pay an order that was for someone else.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var asked = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        order.Invoice = new OrderInvoice { SentUtc = DateTime.UtcNow };
        await harness.Step.SaveAsync(asked, null, requestApproval: true, TestContext.Current.CancellationToken);
        await harness.DecideAsync(order, approve: true, "admin", null, TestContext.Current.CancellationToken);

        // Act: who it was for tries to pay it, and then the buyer does.
        var declined = harness.CheckoutAgain("order-a", 160m, "stranger");
        await harness.BeginPaymentAsync(declined);
        await harness.AddAttemptAsync(declined, PaymentAttemptState.Failed);

        var byWhoAsked = await harness.BeginPaymentAsync(asked);
        order.LeaveAccountPaidByAnother();

        // Assert
        Assert.False(byWhoAsked.IsRefused);
        Assert.Equal(AccountId, order.AccountId);
        Assert.Equal(OrderApprovalStatus.Approved, order.Approval.Status);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ACheckoutOfThePayersOwn_IsCanceled_WhenTheirAccountRejectsIt_UnlessItWasSentOrMayBePaid(bool isSent, bool isBeingPaid)
    {
        // Arrange: the store sent this order to nobody.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: null, 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        if (isSent)
        {
            order.Invoice.SentUtc = DateTime.UtcNow;
        }

        if (isBeingPaid)
        {
            var paying = harness.CheckoutAgain("order-a", 160m, payerId: null);

            await harness.BeginPaymentAsync(paying);
            order.Put(new CheckoutPaymentHold { SessionId = paying.SessionId, HeldUtc = DateTime.UtcNow });
            await harness.AddAttemptAsync(paying, PaymentAttemptState.Pending);
        }

        // Act
        await harness.DecideAsync(order, approve: false, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        harness.OrderService.Verify(service => service.CancelAsync(order, OrderCancelReason.Rejected, It.IsAny<CancellationToken>()), isSent || isBeingPaid ? Times.Never : Times.Once);
        Assert.Equal(isBeingPaid ? AccountId : null, isSent || isBeingPaid ? order.AccountId : null);
        Assert.Equal(isSent, order.Invoice?.SentUtc is not null);
    }

    [Theory]
    [InlineData(OrderApprovalStatus.Pending)]
    [InlineData(OrderApprovalStatus.Approved)]
    public async Task AnOrderOneAccountWasAskedToApprove_IsntTakenByAskingAnother(OrderApprovalStatus status)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = "account-2";
        order.PayersAccount = new OrderPayersAccount();
        order.Approval = new OrderApproval { Status = status, Amount = 160m, Currency = "USD" };

        // Act: also by paying it within this account's limits.
        var problems = await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 60m });

        var refused = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Contains("Another business was asked", problems["approval"]);
        Assert.Contains("Another business was asked", refused.ErrorMessage);
        Assert.Equal(("account-2", status), (order.AccountId, order.Approval.Status));
    }

    [Fact]
    public async Task AnApprovalOfOneAccount_IsntAnothers()
    {
        // Arrange: a buyer of another account asked for and got an approval of an order that was placed for no account.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = "account-2";
        order.PayersAccount = new OrderPayersAccount();
        order.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 160m, Currency = "USD" };

        // Act
        var refused = await harness.BeginPaymentAsync(session);

        // Assert: and a payment that was refused takes it from nobody.
        Assert.True(refused.IsRefused);
        Assert.Equal(("account-2", OrderApprovalStatus.Approved), (order.AccountId, order.Approval.Status));
    }

    /// <summary>
    /// While another account's buyer may still have paid it, an order isn't taken from that account by asking for an approval.
    /// </summary>
    [Theory]
    [InlineData(PaymentAttemptState.Pending, false)]
    [InlineData(PaymentAttemptState.Failed, true)]
    public async Task AnOrderAnotherAccountMayHavePaid_IsntSentForApproval(PaymentAttemptState state, bool isSent)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var other = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "other-buyer");
        var order = harness.Order("order-a");

        order.AccountId = null;
        await harness.BeginPaymentAsync(other);
        order.Put(new CheckoutPaymentHold { SessionId = other.SessionId, HeldUtc = DateTime.UtcNow });
        await harness.AddAttemptAsync(other, state);

        // Act
        var problems = await harness.Step.SaveAsync(harness.CheckoutAgain("order-a", 160m, "buyer-a"), null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(isSent ? "Sent for approval" : "already started on another page", problems["approval"]);
        Assert.Equal(isSent ? AccountId : "account-2", order.AccountId);
    }

    [Theory]
    [InlineData(PaymentAttemptState.Pending, false)]
    [InlineData(PaymentAttemptState.Failed, true)]
    public async Task AnOrderItsOwnBuyerMayHavePaid_IsntSentForApproval(PaymentAttemptState state, bool isSent)
    {
        // Arrange: who it was for buys for no account, and pays by a bank debit that takes days.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var own = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "stranger");
        var order = harness.Order("order-a");

        order.AccountId = null;
        await harness.BeginPaymentAsync(own);
        order.Put(new CheckoutPaymentHold { SessionId = own.SessionId, HeldUtc = DateTime.UtcNow });
        await harness.AddAttemptAsync(own, state);

        // Act
        var problems = await harness.Step.SaveAsync(harness.CheckoutAgain("order-a", 160m, "buyer-a"), null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(isSent ? "Sent for approval" : "already started on another page", problems["approval"]);
        Assert.Equal(isSent ? AccountId : null, order.AccountId);
    }

    [Fact]
    public async Task AnApprovalOfOneAccount_IsntTheOneItsBuyerJoinedLater()
    {
        // Arrange: another account approved the order while its buyer bought for none, and the buyer then joined this one.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 160m);
        var order = harness.Order("order-a");

        order.AccountId = "account-2";
        order.PayersAccount = new OrderPayersAccount();
        order.PurchaseOrderNumber = "THEIRS-1";
        order.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 160m, Currency = "USD" };

        // Act
        await harness.ActivateAsync(session);
        var first = await harness.Step.SaveAsync(session, null, TestContext.Current.CancellationToken);
        var second = await harness.Step.SaveAsync(session, null, TestContext.Current.CancellationToken);
        var refused = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Contains("approval", first.Keys);
        Assert.Contains("approval", second.Keys);
        Assert.Null(B2BCheckoutStepService.GetPurchaseOrderNumber(session));
        Assert.True(refused.IsRefused);

        // Act: this account is asked, and approves it.
        await harness.Step.SaveAsync(session, "PO-1", requestApproval: true, TestContext.Current.CancellationToken);

        var waiting = (order.AccountId, order.Approval.Status, order.PayersAccount, order.PurchaseOrderNumber);

        await harness.DecideAsync(order, approve: true, "admin", null, TestContext.Current.CancellationToken);
        await harness.Step.SaveAsync(session, "PO-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((AccountId, OrderApprovalStatus.Pending, null, "PO-1"), waiting);
        Assert.False((await harness.BeginPaymentAsync(session)).IsRefused);
    }

    [Fact]
    public async Task AnOrderRejectedWhileItsPayerMayHavePaid_StaysTheirs_AndCanStillBePaid()
    {
        // Arrange: a buyer began to pay someone else's order, and then asked for the approval it needs since it grew.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 60m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.Invoice = new OrderInvoice { SentUtc = DateTime.UtcNow };
        order.AccountId = null;
        await harness.BeginPaymentAsync(session);
        order.Put(new CheckoutPaymentHold { SessionId = session.SessionId, HeldUtc = DateTime.UtcNow });
        await harness.AddAttemptAsync(session, PaymentAttemptState.Pending);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 160m });
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Act
        await harness.DecideAsync(order, approve: false, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AccountId, order.AccountId);
        Assert.Equal(60m, (await harness.GetSpentAsync()).Amount);
        Assert.True(QuoteService.CanPay(order, DateTime.UtcNow));

        // Act: who it was for pays it once that payment ended.
        await harness.BeginPaymentAsync(harness.CheckoutAgain("order-a", 160m, "stranger"));
        order.LeaveAccountPaidByAnother();

        // Assert
        Assert.Null(order.AccountId);
        Assert.Null(order.Approval);
    }

    [Fact]
    public async Task ACheckoutOfThePayersOwn_IsCanceled_AlsoWhenTheyBeganToPayItBeforeTheyAsked()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: null, 60m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        await harness.BeginPaymentAsync(session);
        order.Put(new CheckoutPaymentHold { SessionId = session.SessionId, HeldUtc = DateTime.UtcNow });
        await harness.AddAttemptAsync(session, PaymentAttemptState.Pending);
        session.Put(new CheckoutInvoice { Currency = "USD", GrandTotal = 160m });
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Act
        await harness.DecideAsync(order, approve: false, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        harness.OrderService.Verify(service => service.CancelAsync(order, OrderCancelReason.Rejected, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AnOrderAnAccountThatIsGoneApproved_IsPaidByAnother()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 60m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = "an-account-that-is-gone";
        order.PayersAccount = new OrderPayersAccount();
        order.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 60m, Currency = "USD" };

        // Act
        var accepted = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.False(accepted.IsRefused);
        Assert.Equal(AccountId, order.AccountId);
        Assert.Null(order.Approval);
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, false)]

    // Their checkout ended meanwhile: the order is still among theirs, to open and to pay.
    [InlineData(OrderStatus.Draft, true)]
    public async Task SomeoneElsesCheckout_StaysTheirs_WhenThePayersAccountRejectsIt(OrderStatus status, bool isOpen)
    {
        // Arrange: a customer placed it, and a buyer of the account opened it.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        order.Status = status;

        // Act
        await harness.DecideAsync(order, approve: false, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        harness.OrderService.Verify(service => service.CancelAsync(order, It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Null(order.AccountId);
        Assert.Equal(isOpen, order.Invoice is not null);
        Assert.Equal(isOpen, order.IsOpenToBuyer());
    }

    [Fact]
    public async Task AnUnsentDraftOfTheStores_StaysOpen_WhenThePayersAccountRejectsIt()
    {
        // Arrange: staff shared its pay link by hand.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", buyerId: null, 160m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        order.Invoice = new OrderInvoice { CreatedBy = "staff", Note = "As we talked about" };
        await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Act
        await harness.DecideAsync(order, approve: false, "admin", null, TestContext.Current.CancellationToken);

        // Assert
        harness.OrderService.Verify(service => service.CancelAsync(order, It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal((null, "As we talked about"), (order.AccountId, order.Invoice?.Note));
    }

    /// <summary>
    /// What the gate changes of the order is saved before the payment provider is asked, whoever pays it.
    /// </summary>
    [Theory]
    [InlineData("buyer-a", 100)]
    [InlineData("buyer-a", null)]
    [InlineData("stranger", null)]
    public async Task WhoseAccountAnOrderIs_IsCommitted_BeforeItsPaymentIsMade(string payerId, int? budget)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = budget);
        var session = harness.CheckoutBy("order-a", "stranger", 60m, payerId);
        var order = harness.Order("order-a");

        order.AccountId = payerId == "stranger" ? AccountId : null;
        order.PayersAccount = payerId == "stranger" ? new OrderPayersAccount() : null;

        // Act
        await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Equal(payerId == "stranger", order.PayersAccount.IsPaidByAnother);
        harness.Session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ANumberThePayerRemoves_IsntPutOnTheOrderTheyPay()
    {
        // Arrange: the order has a number of who it was for, which the step starts with.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "stranger", 60m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        order.PurchaseOrderNumber = "Q-9";
        await harness.ActivateAsync(session);

        // Act
        var given = B2BCheckoutStepService.GetPurchaseOrderNumber(session);
        await harness.Step.SaveAsync(session, null, TestContext.Current.CancellationToken);
        await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Equal("Q-9", given);
        Assert.Null(order.PurchaseOrderNumber);
        Assert.Equal("Q-9", order.PayersAccount.PurchaseOrderNumber);
    }

    [Fact]
    public void ANumberAnotherAccountGave_IsntShownAsTheOrdersOwn()
    {
        // Arrange: another account began to pay the order before its buyer bought for this one.
        var account = TestB2BAccounts.Create(id: AccountId);
        var order = new Order { AccountId = "account-2", PurchaseOrderNumber = "THEIRS-1", PayersAccount = new OrderPayersAccount() };
        var session = new CheckoutSession { SessionId = "session-1" };

        // Act
        var isGiven = B2BCheckoutStepService.IsGivenByBuyer(order, account, session);

        // Assert
        Assert.False(isGiven);
        Assert.Null(B2BAccountService.GetPurchaseOrderNumber(order, account));
    }

    /// <summary>
    /// The purchase order number of an account that didn't pay the order in the end goes with it.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("OWN-1")]
    public async Task AnOrderPlacedForNoAccount_KeepsNoNumberOfAnAccountThatDidntPayIt(string own)
    {
        // Arrange
        var harness = new B2BOrderHarness(part =>
        {
            part.MonthlyBudget = 100m;
            part.Terms = new AccountTerms { RequirePurchaseOrder = true };
        });
        var left = harness.CheckoutBy("order-a", "stranger", 60m, payerId: "buyer-a");
        var order = harness.Order("order-a");

        order.AccountId = null;
        order.PurchaseOrderNumber = own;

        // Act
        await harness.ActivateAsync(left);
        await harness.Step.SaveAsync(left, "PO-123", TestContext.Current.CancellationToken);

        var saved = order.PurchaseOrderNumber;
        var begun = await harness.BeginPaymentAsync(left);
        var whilePaying = order.PurchaseOrderNumber;

        await harness.AddAttemptAsync(left, PaymentAttemptState.Failed);
        await harness.BeginPaymentAsync(harness.CheckoutAgain("order-a", 60m, "stranger"));
        order.LeaveAccountPaidByAnother();

        // Assert
        Assert.Equal(own, saved);
        Assert.False(begun.IsRefused);
        Assert.Equal("PO-123", whilePaying);
        Assert.Equal(own, order.PurchaseOrderNumber);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    public void AnApprovalsDetails_AreLeftOutOfTheApi_ForABuyerTheAccountDoesntHave(bool hides, bool forStaff, bool shown)
    {
        // Arrange
        var order = new Order
        {
            Currency = "USD",
            Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, HidesReasonFromBuyer = hides, Reason = "budget", RequestedBy = "ana", DecidedBy = "admin", Note = "last one" },
        };

        // Act
        var approval = OrderApiMapper.ToApi(order, isOwed: true, payUrl: null, forStaff).Approval;

        // Assert
        Assert.Equal("approved", approval.Status);
        Assert.Equal(shown ? ("budget", "ana", "admin", "last one") : default, (approval.Reason, approval.RequestedBy, approval.DecidedBy, approval.Note));
    }

    [Theory]
    [InlineData("buyer-a", "pay it from your orders then")]
    [InlineData("buyer-b", "We'll email you when it's decided; open its pay link again then")]
    [InlineData(null, "The order's buyer is emailed when it's decided")]
    public async Task WhoAsksForAnApproval_IsToldHowTheyThenPay(string payerId, string expected)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId);

        // Act
        var problems = await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, problems["approval"]);
    }

    [Fact]
    public void AnAnonymizedOrder_DoesntSayWhoseLimitItWasOver()
    {
        // Arrange
        var order = new Order { Approval = new OrderApproval { Reason = "it's over ana's order limit" } };

        // Act
        order.Anonymize(DateTime.UtcNow);

        // Assert
        Assert.Null(order.Approval.Reason);
    }

    [Theory]
    [InlineData(OrderCancelReason.Replaced, "Pay the newer order instead")]
    [InlineData(OrderCancelReason.Rejected, "An account admin rejected this order")]
    [InlineData(OrderCancelReason.CanceledByStore, "This order was canceled")]
    public async Task ACanceledOrderThatNeedsApproval_SaysWhyItCantBePaid(OrderCancelReason reason, string expected)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 160m);

        harness.Cancel("order-a", reason);

        // Act
        var problems = await harness.Step.SaveAsync(session, null, requestApproval: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, problems["approval"]);
    }

    [Fact]
    public async Task ACheckoutThatGetsTheStepAsItsPaymentBegins_IsShownTheStepFirst()
    {
        // Arrange: the payment page was open when its buyer came to buy for the account.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 60m);

        await harness.LoadAsync(session);

        // Act: a second tab still shows the payment page when the first one was refused.
        var refused = await harness.BeginPaymentAsync(session);
        var refusedAgain = await harness.BeginPaymentAsync(session);
        await harness.Step.SaveAsync(session, "PO-1", TestContext.Current.CancellationToken);
        var accepted = await harness.BeginPaymentAsync(session);

        // Assert: it couldn't complete without the step, so no payment was begun.
        Assert.True(refused.IsRefused);
        Assert.True(refusedAgain.IsRefused);
        Assert.Contains("Open the checkout again", refused.ErrorMessage);
        Assert.False(refused.InvoiceChanged);
        Assert.False(accepted.IsRefused);
    }

    [Fact]
    public async Task SomeoneElseWhoPays_CanCorrectTheNumberTheyGave()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 60m, payerId: null);

        // Act
        await harness.Step.SaveAsync(session, "PO-118", TestContext.Current.CancellationToken);
        await harness.Step.SaveAsync(session, "PO-181", TestContext.Current.CancellationToken);
        var corrected = harness.Order("order-a").PurchaseOrderNumber;

        // The buyer gives it another one, which then stays, however often the payer saves the step.
        harness.Order("order-a").PurchaseOrderNumber = "PO-7";
        await harness.Step.SaveAsync(session, "PO-182", TestContext.Current.CancellationToken);
        await harness.Step.SaveAsync(session, "PO-183", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("PO-181", corrected);
        Assert.Equal("PO-7", harness.Order("order-a").PurchaseOrderNumber);
    }

    [Theory]
    [InlineData("account-1", true)]
    [InlineData("account-2", false)]
    [InlineData("an-account-that-is-gone", false)]
    public async Task AnAccountsTerms_PayItsOwnOrdersOnly(string orderAccountId, bool offered)
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.Terms = new AccountTerms { NetDays = 30 });
        var session = harness.Checkout("order-a", "buyer-a", 60m);

        harness.Order("order-a").AccountId = orderAccountId;

        // Act
        var (account, amount) = await harness.Terms.GetForCheckoutAsync(new CheckoutFlow(session), new CheckoutInvoice { Currency = "USD", GrandTotal = 60m }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(offered ? AccountId : null, account?.AccountId);
        Assert.Equal(offered ? 60m : 0m, amount);
    }

    [Fact]
    public async Task ACheckoutThatIsBeingPaid_GetsTheStepToAskIn_WhenAnotherPaymentOfItIsRefused()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.Checkout("order-a", "buyer-a", 160m);

        session.Status = CheckoutSessionStatus.AwaitingProvider;
        await harness.AddAttemptAsync(session, PaymentAttemptState.Pending);
        await harness.LoadAsync(session);

        // Act
        var refused = await harness.BeginPaymentAsync(session);

        // Assert: it is done already, as a step to fill in would keep the payment under way from completing.
        Assert.True(refused.IsRefused);
        Assert.True(refused.CheckoutChanged);
        Assert.True(B2BCheckoutStepService.HasStep(session));
        Assert.False(B2BCheckoutStepService.IsUnfinished(session));
    }

    [Fact]
    public async Task ANumberTypedWhileAskingForApproval_IsntTakenForTheBuyers()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);
        var session = harness.CheckoutBy("order-a", "buyer-a", 160m, payerId: null);

        // Act
        var sent = await harness.Step.SaveAsync(session, "PO-118", requestApproval: true, TestContext.Current.CancellationToken);
        harness.Order("order-a").Approval.Status = OrderApprovalStatus.Approved;

        var asked = harness.Order("order-a").PurchaseOrderNumber;
        var problems = await harness.Step.SaveAsync(session, "PO-181", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("give the purchase order number again", sent["approval"]);
        Assert.Null(asked);
        Assert.Empty(problems);
        Assert.Equal("PO-181", harness.Order("order-a").PurchaseOrderNumber);
    }
}
