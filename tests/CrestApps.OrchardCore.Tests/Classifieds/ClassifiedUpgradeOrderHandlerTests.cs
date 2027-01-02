using CrestApps.OrchardCore.Classifieds;
using CrestApps.OrchardCore.Classifieds.Handlers;
using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Classifieds.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Classifieds;

/// <summary>
/// An upgrade features its listing once, when its money is in: at the order for one paid at checkout, when the balance is
/// paid for one paid later, and at the order for a product set to be delivered before payment.
/// </summary>
public sealed class ClassifiedUpgradeOrderHandlerTests
{
    private static readonly DateTime _now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task AnUpgrade_IsAppliedOnce_WhenItsMoneyIsIn(bool paidLater, bool deliverBeforePayment, bool appliedAtTheOrder)
    {
        // Arrange
        var listing = new ContentItem { ContentItemId = "listing-1" };
        listing.Weld(new ClassifiedPart { Status = ClassifiedStatus.Pending });

        var upgrade = new ContentItem { ContentItemId = "upgrade-1" };
        upgrade.Weld(new ClassifiedUpgradePart { Kind = ClassifiedUpgradeKind.Feature, Days = 7 });
        upgrade.Weld(new ProductPart { DeliverBeforePayment = deliverBeforePayment });

        var content = new Mock<IContentManager>();
        content.Setup(manager => manager.GetAsync("listing-1", It.IsAny<VersionOptions>())).ReturnsAsync(listing);
        content.Setup(manager => manager.GetAsync("upgrade-1", It.IsAny<VersionOptions>())).ReturnsAsync(upgrade);

        var service = new ClassifiedService(content.Object, null, null, null, Mock.Of<IClock>(clock => clock.UtcNow == _now), new PassThroughStringLocalizer<ClassifiedService>(), null, null);
        var handler = new ClassifiedUpgradeOrderHandler(content.Object, service);
        var order = new Order
        {
            ItemId = "order-1",
            PaymentDeferred = paidLater,
            Lines =
            [
                new OrderLine
                {
                    LineId = "line-1",
                    ContentItemId = "upgrade-1",
                    Quantity = 1,
                    Details = new Dictionary<string, string> { [ClassifiedsConstants.ListingDetail] = "listing-1" },
                },
            ],
        };

        // Act
        await handler.PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);
        var atTheOrder = FeaturedUntil(listing);

        if (paidLater)
        {
            order.PaymentSettledUtc = _now;
            await handler.PaymentSettledAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);
        }

        // Assert: seven days, once.
        Assert.Equal(appliedAtTheOrder ? _now.AddDays(7) : null, atTheOrder);
        Assert.Equal(_now.AddDays(7), FeaturedUntil(listing));
    }

    private static DateTime? FeaturedUntil(ContentItem listing)
        => listing.TryGet<ClassifiedPart>(out var part) ? part.FeaturedUntilUtc : null;
}
