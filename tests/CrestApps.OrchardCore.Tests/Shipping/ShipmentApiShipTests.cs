using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Api;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// The commerce API ships a waiting shipment with what the request says, and with what the shipment has for the rest: a
/// request without tracking cleared the carrier and tracking number of a label bought for it.
/// </summary>
public sealed class ShipmentApiShipTests
{
    [Theory]
    [InlineData(null, null, "USPS", "94001")]
    [InlineData("UPS", "1Z999", "UPS", "1Z999")]
    [InlineData(null, "1Z999", null, "1Z999")]
    [InlineData("UPS", null, "UPS", null)]
    public async Task ShipAsync_KeepsTheTrackingTheShipmentHas_UnlessItIsGiven(string carrier, string number, string expectedCarrier, string expectedNumber)
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, Carrier = "USPS", TrackingNumber = "94001", Note = "Fragile" };
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(shipment);
        ShipmentDetails details = null;
        var service = new Mock<IShipmentService>();
        service.Setup(value => value.ShipAsync(shipment, It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>()))
            .Callback((Shipment _, ShipmentDetails given, CancellationToken _) => details = given)
            .ReturnsAsync(ShipmentResult.Success(shipment));

        // Act
        await ShipmentApiEndpoints.ShipAsync(
            "shipment-1",
            new ApiShipRequest { Carrier = carrier, TrackingNumber = number },
            new DefaultHttpContext { User = TestSecurity.User("pat") },
            TestSecurity.Granting(ShippingPermissions.FulfillOrders),
            shipments.Object,
            service.Object);

        // Assert
        Assert.Equal((expectedCarrier, expectedNumber, "Fragile"), (details.Carrier, details.TrackingNumber, details.Note));
    }
}
