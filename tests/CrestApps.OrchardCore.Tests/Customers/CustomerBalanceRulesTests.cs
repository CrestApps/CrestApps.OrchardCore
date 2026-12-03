using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Services;

namespace CrestApps.OrchardCore.Tests.Customers;

/// <summary>
/// The customer page's Store credit and Rewards cards check a change through <see cref="CustomerBalanceRules"/> before
/// they make it. These tests pin the checks the cards made before they moved there, in the same order: an account
/// first, then an amount, then (for credit) a three-letter currency, then a reason.
/// </summary>
public sealed class CustomerBalanceRulesTests
{
    private static readonly Customer _member = new() { UserId = "user-1" };
    private static readonly Customer _guest = new();

    /// <summary>
    /// A guest can't be given credit, whatever else is entered.
    /// </summary>
    [Fact]
    public void CheckStoreCredit_ForAGuest_IsRefusedFirst()
    {
        // Act
        var problem = CustomerBalanceRules.CheckStoreCredit(_guest, null, null, null);

        // Assert
        Assert.Equal(CustomerBalanceProblem.NoAccount, problem);
    }

    /// <summary>
    /// No amount, or zero, is refused before the currency and the reason are looked at.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void CheckStoreCredit_WithoutAnAmount_IsRefused(int? amount)
    {
        // Act
        var problem = CustomerBalanceRules.CheckStoreCredit(_member, amount, null, null);

        // Assert
        Assert.Equal(CustomerBalanceProblem.NoAmount, problem);
    }

    /// <summary>
    /// A currency that is not three letters long is refused before the reason is looked at.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USDX")]
    public void CheckStoreCredit_WithoutAThreeLetterCurrency_IsRefused(string currency)
    {
        // Act
        var problem = CustomerBalanceRules.CheckStoreCredit(_member, 25m, currency, null);

        // Assert
        Assert.Equal(CustomerBalanceProblem.InvalidCurrency, problem);
    }

    /// <summary>
    /// A change without a reason is refused.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void CheckStoreCredit_WithoutAReason_IsRefused(string reason)
    {
        // Act
        var problem = CustomerBalanceRules.CheckStoreCredit(_member, -10m, "USD", reason);

        // Assert
        Assert.Equal(CustomerBalanceProblem.NoReason, problem);
    }

    /// <summary>
    /// Credit given or taken away, with a currency and a reason, can be made.
    /// </summary>
    [Theory]
    [InlineData(25)]
    [InlineData(-10)]
    public void CheckStoreCredit_ForAValidChange_IsAccepted(int amount)
    {
        // Act
        var problem = CustomerBalanceRules.CheckStoreCredit(_member, amount, "USD", "Goodwill");

        // Assert
        Assert.Null(problem);
    }

    /// <summary>
    /// The points checks come in the order account, points, reason.
    /// </summary>
    [Fact]
    public void CheckPoints_RefusesInTheCardsOrder()
    {
        // Act and Assert
        Assert.Equal(CustomerBalanceProblem.NoAccount, CustomerBalanceRules.CheckPoints(_guest, 0, null));
        Assert.Equal(CustomerBalanceProblem.NoAmount, CustomerBalanceRules.CheckPoints(_member, null, null));
        Assert.Equal(CustomerBalanceProblem.NoAmount, CustomerBalanceRules.CheckPoints(_member, 0, "Goodwill"));
        Assert.Equal(CustomerBalanceProblem.NoReason, CustomerBalanceRules.CheckPoints(_member, 50, " "));
    }

    /// <summary>
    /// Points given or taken away, with a reason, can be changed.
    /// </summary>
    [Theory]
    [InlineData(50)]
    [InlineData(-20)]
    public void CheckPoints_ForAValidChange_IsAccepted(int points)
    {
        // Act
        var problem = CustomerBalanceRules.CheckPoints(_member, points, "Birthday");

        // Assert
        Assert.Null(problem);
    }
}
