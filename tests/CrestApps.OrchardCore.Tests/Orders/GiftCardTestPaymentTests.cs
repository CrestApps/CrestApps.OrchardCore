using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Handlers;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Issue 1853: a gift card bought with a test payment on a live store was paid for with nothing, so nobody can spend it.
/// </summary>
public sealed class GiftCardTestPaymentTests
{
    [Fact]
    public async Task AGiftCardBoughtWithATestPayment_IsTurnedOff_AndNeverEmailed()
    {
        // Arrange
        var cards = new List<GiftCard>();
        var store = new Mock<IGiftCardStore>();
        store.Setup(s => s.ListByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        store.Setup(s => s.CreateAsync(It.IsAny<GiftCard>(), It.IsAny<CancellationToken>()))
            .Callback((GiftCard card, CancellationToken _) => cards.Add(card))
            .Returns(ValueTask.CompletedTask);

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(d => d.GetTypeDefinitionAsync("GiftCard")).ReturnsAsync(new ContentTypeDefinition("GiftCard", "Gift card", [new ContentTypePartDefinition("GiftCardPart", new ContentPartDefinition("GiftCardPart"), [])], []));

        // Nothing in the sender works, so an email fails the test.
        var services = new ServiceCollection()
            .AddSingleton(new GiftCardService(store.Object, Mock.Of<global::YesSql.ISession>(), Mock.Of<IDistributedLock>(), Mock.Of<IClock>()))
            .AddSingleton((GiftCardEmailSender)RuntimeHelpers.GetUninitializedObject(typeof(GiftCardEmailSender)))
            .AddSingleton(Mock.Of<IOrderService>())
            .BuildServiceProvider();
        var handler = new GiftCardOrderEventHandler(definitions.Object, store.Object, services, new PassThroughStringLocalizer<GiftCardOrderEventHandler>());
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "1001",
            Currency = "USD",
            CustomerEmail = "staff@example.test",
            IsTestPayment = true,
            Lines = [new OrderLine { LineId = "card", ContentType = "GiftCard", Quantity = 1, UnitPrice = 50m }],
        };

        // Act
        await handler.PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(Assert.Single(cards).IsEnabled);
    }
}
