using CrestApps.OrchardCore.Products.Core.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// The shared currency drop-down: every editor offers the managed currencies as "USD (US Dollar)", keeps a stored code
/// that is not managed, and gets nothing when there is no managed currency so it can fall back to a text box.
/// </summary>
public sealed class CurrencySelectListExtensionsTests
{
    private static readonly CurrencyDefinition[] _currencies =
    [
        new() { CurrencyCode = "EUR", DisplayName = "Euro" },
        new() { CurrencyCode = "USD", DisplayName = "US Dollar" },
    ];

    [Fact]
    public void ToSelectList_NamesEachCurrency_AndSelectsTheChosenOne()
    {
        // Act
        var items = _currencies.ToSelectList("usd");

        // Assert
        Assert.Equal(["EUR (Euro)", "USD (US Dollar)"], items.Select(item => item.Text));
        Assert.Equal("USD", Assert.Single(items, item => item.Selected).Value);
    }

    [Fact]
    public void ToSelectList_KeepsAStoredCodeThatIsNotManaged()
    {
        // Act
        var items = _currencies.ToSelectList("gbp");

        // Assert
        Assert.Equal(3, items.Count);
        Assert.Equal("GBP", items[0].Value);
        Assert.True(items[0].Selected);
    }

    [Fact]
    public async Task GetSelectListAsync_IsNull_WithoutManagedCurrencies()
    {
        // Arrange
        var empty = new Mock<IProductCurrencyProvider>();
        empty
            .Setup(provider => provider.GetCurrenciesAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyList<CurrencyDefinition>>(Array.Empty<CurrencyDefinition>()));

        var managed = new Mock<IProductCurrencyProvider>();
        managed
            .Setup(provider => provider.GetCurrenciesAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IReadOnlyList<CurrencyDefinition>>(_currencies));

        // Act
        var none = await ((IProductCurrencyProvider)null).GetSelectListAsync("USD", TestContext.Current.CancellationToken);
        var nothingManaged = await empty.Object.GetSelectListAsync("USD", TestContext.Current.CancellationToken);
        var list = await managed.Object.GetSelectListAsync(null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(none);
        Assert.Null(nothingManaged);
        Assert.Equal(2, list.Count);
        Assert.DoesNotContain(list, item => item.Selected);
    }
}
