using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Orders.Core.Models;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// An order limit and a monthly budget are in the store's currency: an amount in another one is compared once it is
/// converted, and one that can't be needs an account admin's approval.
/// </summary>
public sealed class B2BOrderCurrencyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOrderInACurrencyThatCantBeConverted_NeedsApproval_AndTheStepSaysSo(bool hasOrderLimit)
    {
        // Arrange: 40 is under both limits as a number, but they are in USD.
        var harness = new B2BOrderHarness(part =>
        {
            part.OrderLimits = hasOrderLimit ? [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }] : [];
            part.MonthlyBudget = hasOrderLimit ? null : 100m;
        });
        var session = harness.Checkout("order-a", "buyer-a", 40m, currency: "EUR");

        // Act
        var (_, reason) = await harness.Step.GetApprovalAsync(session, TestContext.Current.CancellationToken);
        var refused = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Contains("EUR", reason);
        Assert.Contains("USD", reason);
        Assert.True(refused.IsRefused);
    }

    [Fact]
    public async Task AnOrderInACurrencyThatCanBeConverted_IsComparedInTheStoresCurrency()
    {
        // Arrange: a euro is worth two dollars.
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }], euroRate: 2m);

        // Act
        var within = await harness.BeginPaymentAsync(harness.Checkout("within", "buyer-a", 25m, currency: "EUR"));
        var over = await harness.BeginPaymentAsync(harness.Checkout("over", "buyer-a", 26m, currency: "EUR"));

        // Assert
        Assert.False(within.IsRefused);
        Assert.True(over.IsRefused);
    }

    [Fact]
    public async Task ABudgetSpentInACurrencyThatCantBeConverted_NeedsApprovalForTheNextOrder()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Add(new Order { ItemId = "paid", Status = OrderStatus.Paid, Currency = "EUR", Subtotal = 40m, Total = 40m, PaidUtc = DateTime.UtcNow });

        var session = harness.Checkout("order-a", "buyer-a", 10m);

        // Act
        var (_, reason) = await harness.Step.GetApprovalAsync(session, TestContext.Current.CancellationToken);
        var refused = await harness.BeginPaymentAsync(session);

        // Assert
        Assert.Contains("€40", reason);
        Assert.True(refused.IsRefused);
    }

    [Fact]
    public async Task AnAccountWithoutLimits_BuysInAnyCurrency()
    {
        // Arrange
        var harness = new B2BOrderHarness(_ => { });

        // Act
        var accepted = await harness.BeginPaymentAsync(harness.Checkout("order-a", "buyer-a", 40m, currency: "EUR"));

        // Assert
        Assert.False(accepted.IsRefused);
    }

    [Fact]
    public async Task AnAccountWithAnOrderLimitAlone_IsntHeldUpByWhatItSpentInAnotherCurrency()
    {
        // Arrange
        var harness = new B2BOrderHarness(part => part.OrderLimits = [new BuyerOrderLimit { UserId = "buyer-a", Limit = 50m }]);

        harness.Add(new Order { ItemId = "paid", Status = OrderStatus.Paid, Currency = "EUR", Subtotal = 40m, Total = 40m, PaidUtc = DateTime.UtcNow });

        // Act
        var within = await harness.BeginPaymentAsync(harness.Checkout("within", "buyer-a", 50m));
        var over = await harness.BeginPaymentAsync(harness.Checkout("over", "buyer-a", 51m));

        // Assert
        Assert.False(within.IsRefused);
        Assert.True(over.IsRefused);
    }

    [Fact]
    public async Task AnOrderThatCostsNothing_NeedsNoApproval_InAnyCurrency()
    {
        // Arrange: part of the month's spending can't be converted.
        var harness = new B2BOrderHarness(part => part.MonthlyBudget = 100m);

        harness.Add(new Order { ItemId = "paid", Status = OrderStatus.Paid, Currency = "EUR", Subtotal = 40m, Total = 40m, PaidUtc = DateTime.UtcNow });

        // Act
        var accepted = await harness.BeginPaymentAsync(harness.Checkout("order-a", "buyer-a", 0m, currency: "EUR"));

        // Assert
        Assert.False(accepted.IsRefused);
    }
}
