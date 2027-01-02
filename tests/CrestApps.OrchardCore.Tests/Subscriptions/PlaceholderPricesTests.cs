using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// When the price of a plan is still the example it came with.
/// </summary>
public sealed class PlaceholderPricesTests
{
    [Theory]
    [InlineData(49, 49, false, true)]
    [InlineData(49, 59, false, false)]
    [InlineData(null, 49, false, false)]
    [InlineData(49, 49, true, false)]
    public void APlan_HasItsExamplePrice_UntilItsPriceIsDecided(int? example, int price, bool hasNamedPrices, bool expected)
    {
        // Arrange
        var plan = new ContentItem();
        plan.Weld(new SubscriptionPart { PlaceholderPrice = example });
        plan.Weld(new ProductPart { Price = price });

        if (hasNamedPrices)
        {
            plan.Weld(new ProductPricePart { Prices = [new ProductPrice { Amount = 10 }] });
        }

        // Act & Assert
        Assert.Equal(expected, plan.HasPlaceholderPrice());
    }

    [Fact]
    public void AnItemThatIsNoPlan_HasNone()
    {
        // Act & Assert
        Assert.False(new ContentItem().HasPlaceholderPrice());
        Assert.False(((ContentItem)null).HasPlaceholderPrice());
    }
}
