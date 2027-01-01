using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Controllers;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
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
        using var controller = CreateController(shipments, service, notifier, session.Object);

        // Act
        var answer = await controller.Deliver("shipment-1");

        // Assert
        Assert.Equal("OrdersDetail", Assert.IsType<RedirectToRouteResult>(answer).RouteName);
        Assert.Equal(expected, Assert.Single(notifier.Entries).Type);
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The page was opened before the shipment's label was bought, so it posts no tracking number, and the carrier the shipment
    /// had then. That cleared the label's tracking.
    /// </summary>
    /// <param name="labelUrl">The label bought meanwhile, if any.</param>
    /// <param name="carrier">The carrier posted.</param>
    /// <param name="number">The tracking number posted.</param>
    /// <param name="expectedCarrier">The carrier the shipment leaves with.</param>
    /// <param name="expectedNumber">The number the shipment leaves with.</param>
    [Theory]
    [InlineData("https://labels.example.com/1.pdf", null, null, "USPS", "94001")]
    [InlineData("https://labels.example.com/1.pdf", "UPS", " ", "USPS", "94001")]
    [InlineData("https://labels.example.com/1.pdf", "UPS", "1Z999", "UPS", "1Z999")]
    [InlineData(null, "UPS", null, "UPS", null)]
    public async Task Ship_FromAPageOlderThanTheLabel_KeepsTheLabelsTracking(string labelUrl, string carrier, string number, string expectedCarrier, string expectedNumber)
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, LabelUrl = labelUrl, Carrier = "USPS", TrackingNumber = "94001" };
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(shipment);
        ShipmentDetails details = null;
        var service = new Mock<IShipmentService>();
        service.Setup(value => value.ShipAsync(shipment, It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>()))
            .Callback((Shipment _, ShipmentDetails given, CancellationToken _) => details = given)
            .ReturnsAsync(ShipmentResult.Success(shipment));
        using var controller = CreateController(shipments, service, new RecordingNotifier(), Mock.Of<ISession>());

        // Act
        await controller.Ship("shipment-1", new ShipShipmentViewModel { Carrier = carrier, TrackingNumber = number });

        // Assert
        Assert.Equal((expectedCarrier, expectedNumber), (details.Carrier, details.TrackingNumber));
    }

    /// <summary>
    /// The page asks before it removes a label that was paid for. One opened before the label was bought didn't ask.
    /// </summary>
    /// <param name="labelUrl">The shipment's label, if any.</param>
    /// <param name="withLabel">Whether staff agreed to lose it.</param>
    /// <param name="removed">Whether the shipment is removed.</param>
    [Theory]
    [InlineData("https://labels.example.com/1.pdf", false, false)]
    [InlineData("https://labels.example.com/1.pdf", true, true)]
    [InlineData(null, false, true)]
    public async Task Delete_LosesALabelOnlyWhenStaffAgreed(string labelUrl, bool withLabel, bool removed)
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, LabelUrl = labelUrl };
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(shipment);
        var service = new Mock<IShipmentService>();
        service.Setup(value => value.DeleteAsync(shipment, true, It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Success(shipment));
        service.Setup(value => value.DeleteAsync(shipment, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(labelUrl is null ? ShipmentResult.Success(shipment) : ShipmentResult.Fail(ShipmentError.HasLabel));
        var notifier = new RecordingNotifier();
        using var controller = CreateController(shipments, service, notifier, Mock.Of<ISession>());

        // Act
        await controller.Delete("shipment-1", withLabel);

        // Assert
        service.Verify(value => value.DeleteAsync(shipment, withLabel, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(removed ? NotifyType.Success : NotifyType.Warning, Assert.Single(notifier.Entries).Type);
    }

    [Fact]
    public async Task Delete_WhileALabelIsBeingBought_RemovesNothing()
    {
        // Arrange
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1 });
        var service = new Mock<IShipmentService>();
        var notifier = new RecordingNotifier();
        using var controller = CreateController(shipments, service, notifier, Mock.Of<ISession>(), Mock.Of<IDistributedLock>());

        // Act
        var answer = await controller.Delete("shipment-1");

        // Assert
        Assert.Equal("OrdersDetail", Assert.IsType<RedirectToRouteResult>(answer).RouteName);
        Assert.Empty(service.Invocations);
        Assert.Equal(NotifyType.Warning, Assert.Single(notifier.Entries).Type);
    }

    private static ShipmentsAdminController CreateController(Mock<IShipmentStore> shipments, Mock<IShipmentService> service, RecordingNotifier notifier, ISession session, IDistributedLock distributedLock = null)
        => new(
            Mock.Of<IOrderStore>(),
            shipments.Object,
            service.Object,
            TestSecurity.Granting(ShippingPermissions.FulfillOrders),
            notifier,
            new ShipmentSaver(session, Mock.Of<IStore>(), NullLogger<ShipmentSaver>.Instance),
            distributedLock ?? new LocalLock(NullLogger<LocalLock>.Instance),
            new PassThroughHtmlLocalizer<ShipmentsAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
        };
}
