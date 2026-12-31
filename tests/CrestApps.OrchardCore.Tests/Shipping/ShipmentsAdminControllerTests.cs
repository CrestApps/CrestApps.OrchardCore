using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Controllers;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// A shipment changed from the order's page is saved before staff are told it was changed. The save ran after the notice, so
/// someone else changing the shipment at the same moment left a notice for a change that was lost.
/// </summary>
public sealed class ShipmentsAdminControllerTests
{
    [Theory]
    [InlineData(false, NotifyType.Success)]
    [InlineData(true, NotifyType.Error)]
    public async Task Deliver_SaysWhatWasSaved(bool conflict, NotifyType expected)
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, Status = ShipmentStatus.Shipped };
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(shipment);
        var service = new Mock<IShipmentService>();
        service.Setup(value => value.DeliverAsync(shipment, It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Success(shipment));
        var session = new Mock<ISession>();
        var saving = session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()));

        if (conflict)
        {
            saving.ThrowsAsync(new ConcurrencyException(new Document()));
        }
        else
        {
            saving.Returns(Task.CompletedTask);
        }

        var notifier = new RecordingNotifier();
        using var controller = new ShipmentsAdminController(
            Mock.Of<IOrderStore>(),
            shipments.Object,
            service.Object,
            TestSecurity.Granting(ShippingPermissions.FulfillOrders),
            notifier,
            session.Object,
            new PassThroughHtmlLocalizer<ShipmentsAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
        };

        // Act
        var answer = await controller.Deliver("shipment-1");

        // Assert
        Assert.Equal("OrdersDetail", Assert.IsType<RedirectToRouteResult>(answer).RouteName);
        Assert.Equal(expected, Assert.Single(notifier.Entries).Type);
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
