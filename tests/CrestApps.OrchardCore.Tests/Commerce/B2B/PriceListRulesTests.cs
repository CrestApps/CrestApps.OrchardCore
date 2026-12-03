using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// The Price lists page's rules, which moved from <c>PriceListsAdminController</c> into <see cref="PriceListRules"/>.
/// These pin what the page did before the move: a name, a percentage from 0 to 100 (zero or blank is none), at most
/// 5,000 prices, a later price for a SKU replacing an earlier one, the values saved in the store's currency, and a
/// deleted list putting only its own accounts back on the store's prices before the list goes.
/// </summary>
public sealed class PriceListRulesTests
{
    /// <summary>
    /// A named list with a percentage and a few prices has no problem, and keeps the percentage.
    /// </summary>
    [Fact]
    public void Check_WhenTheListIsGood_ReturnsNoProblemAndKeepsThePercentage()
    {
        // Act
        var problems = PriceListRules.Check("Wholesale", "12.5", 3, out var percentOff);

        // Assert
        Assert.Empty(problems);
        Assert.Equal(12.5m, percentOff);
    }

    /// <summary>
    /// A blank name, a percentage out of 0 to 100 and more than 5,000 prices are each a problem.
    /// </summary>
    [Fact]
    public void Check_WhenEveryValueIsBad_ReturnsEachProblem()
    {
        // Act
        var problems = PriceListRules.Check("  ", "101", 5001, out var percentOff);

        // Assert
        Assert.Equal([PriceListProblem.NameRequired, PriceListProblem.PercentOffOutOfRange, PriceListProblem.TooManyEntries], problems);
        Assert.Null(percentOff);
    }

    /// <summary>
    /// The percentage is read with a decimal point; blank or zero is no percentage, and a negative or unreadable one is
    /// refused.
    /// </summary>
    [Theory]
    [InlineData(null, false, null)]
    [InlineData(" ", false, null)]
    [InlineData("0", false, null)]
    [InlineData("100", false, 100.0)]
    [InlineData("-1", true, null)]
    [InlineData("ten", true, null)]
    [InlineData("10,5", true, null)]
    public void Check_ReadsThePercentageAsThePageDid(string text, bool refused, double? expected)
    {
        // Act
        var problems = PriceListRules.Check("Wholesale", text, 0, out var percentOff);

        // Assert
        Assert.Equal(refused, problems.Contains(PriceListProblem.PercentOffOutOfRange));
        Assert.Equal(expected is null ? null : (decimal)expected.Value, percentOff);
    }

    /// <summary>
    /// Exactly 5,000 prices is allowed; one more is not.
    /// </summary>
    [Fact]
    public void Check_AllowsUpToTheMostPrices()
    {
        // Act
        var atLimit = PriceListRules.Check("Wholesale", null, PriceListRules.MaxEntries, out _);
        var overLimit = PriceListRules.Check("Wholesale", null, PriceListRules.MaxEntries + 1, out _);

        // Assert
        Assert.Equal(5000, PriceListRules.MaxEntries);
        Assert.Empty(atLimit);
        Assert.Equal([PriceListProblem.TooManyEntries], overLimit);
    }

    /// <summary>
    /// A later price for a SKU replaces the earlier one, whatever the case of the SKU.
    /// </summary>
    [Fact]
    public void TryAddEntry_ALaterPriceForTheSameSku_ReplacesTheEarlierOne()
    {
        // Arrange
        var entries = new List<PriceListEntry>();

        // Act
        var first = PriceListRules.TryAddEntry(entries, "HAT-1", 24.5m);
        var other = PriceListRules.TryAddEntry(entries, "CAP-2", 10m);
        var again = PriceListRules.TryAddEntry(entries, "hat-1", 22m);

        // Assert
        Assert.True(first && other && again);
        Assert.Equal([("CAP-2", 10m), ("hat-1", 22m)], entries.Select(entry => (entry.Sku, entry.UnitPrice)));
    }

    /// <summary>
    /// A blank SKU, a SKU longer than 100 characters and a negative price are refused and add nothing.
    /// </summary>
    [Theory]
    [InlineData("", 1)]
    [InlineData(null, 1)]
    [InlineData("TOO-LONG", 1)]
    [InlineData("HAT-1", -0.01)]
    public void TryAddEntry_WhenTheLineIsBad_AddsNothing(string sku, double price)
    {
        // Arrange
        var entries = new List<PriceListEntry>();
        var value = sku == "TOO-LONG" ? new string('A', PriceListRules.MaxSkuLength + 1) : sku;

        // Act
        var added = PriceListRules.TryAddEntry(entries, value, (decimal)price);

        // Assert
        Assert.False(added);
        Assert.Empty(entries);
    }

    /// <summary>
    /// A SKU of exactly 100 characters and a free item are accepted.
    /// </summary>
    [Fact]
    public void TryAddEntry_AcceptsTheLongestSkuAndAZeroPrice()
    {
        // Arrange
        var entries = new List<PriceListEntry>();

        // Act
        var added = PriceListRules.TryAddEntry(entries, new string('A', 100), 0m);

        // Assert
        Assert.True(added);
        Assert.Single(entries);
    }

    /// <summary>
    /// The checked values are saved as the page saved them: the name trimmed, the prices in the store's currency.
    /// </summary>
    [Fact]
    public void Apply_SavesTheValuesInTheStoresCurrency()
    {
        // Arrange
        var list = new PriceList { Name = "Old", Currency = "EUR", PercentOff = 5m, Entries = [new PriceListEntry { Sku = "OLD", UnitPrice = 1m }] };
        var entries = new List<PriceListEntry> { new() { Sku = "HAT-1", UnitPrice = 20m } };

        // Act
        PriceListRules.Apply(list, "  Wholesale  ", null, entries, "USD");

        // Assert
        Assert.Equal("Wholesale", list.Name);
        Assert.Null(list.PercentOff);
        Assert.Same(entries, list.Entries);
        Assert.Equal("USD", list.Currency);
    }

    /// <summary>
    /// Deleting a list takes each account on it off the list and saves it, and only then deletes the list.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_PutsTheListsAccountsBackOnTheStoresPrices_ThenDeletesTheList()
    {
        // Arrange
        var list = new PriceList { ItemId = "wholesale", Name = "Wholesale" };
        var first = TestB2BAccounts.Create("account-1", configure: part => part.PriceListId = "wholesale");
        var second = TestB2BAccounts.Create("account-2", configure: part => part.PriceListId = "wholesale");
        var steps = new List<string>();
        var accounts = new Mock<IB2BAccountStore>();
        var priceLists = new Mock<IPriceListStore>();

        accounts
            .Setup(store => store.ListByPriceListAsync("wholesale", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { first, second });

        accounts
            .Setup(store => store.SaveAsync(It.IsAny<B2BAccount>()))
            .Callback<B2BAccount>(account => steps.Add($"save {account.ContentItem.ContentItemId} {account.Part.PriceListId ?? "none"}"))
            .Returns(Task.CompletedTask);

        priceLists
            .Setup(store => store.DeleteAsync(list, It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("delete wholesale"))
            .Returns(ValueTask.FromResult(true));

        // Act
        var onList = await PriceListRules.DeleteAsync(priceLists.Object, accounts.Object, list, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["save account-1 none", "save account-2 none", "delete wholesale"], steps);
        Assert.Equal([first, second], onList);
        accounts.Verify(store => store.ListByPriceListAsync("wholesale", It.IsAny<CancellationToken>()), Times.Once);
        accounts.Verify(store => store.SaveAsync(It.IsAny<B2BAccount>()), Times.Exactly(2));
        priceLists.Verify(store => store.DeleteAsync(It.IsAny<PriceList>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Deleting a list that no account is on saves no account and deletes the list.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_WhenNoAccountIsOnTheList_SavesNoAccount()
    {
        // Arrange
        var list = new PriceList { ItemId = "unused" };
        var accounts = new Mock<IB2BAccountStore>();
        var priceLists = new Mock<IPriceListStore>();

        accounts
            .Setup(store => store.ListByPriceListAsync("unused", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<B2BAccount>());

        priceLists
            .Setup(store => store.DeleteAsync(list, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.FromResult(true));

        // Act
        await PriceListRules.DeleteAsync(priceLists.Object, accounts.Object, list, TestContext.Current.CancellationToken);

        // Assert
        accounts.Verify(store => store.SaveAsync(It.IsAny<B2BAccount>()), Times.Never);
        priceLists.Verify(store => store.DeleteAsync(list, It.IsAny<CancellationToken>()), Times.Once);
    }
}
