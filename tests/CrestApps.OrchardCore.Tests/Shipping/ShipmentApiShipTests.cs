using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Api;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// The commerce API ships a waiting shipment with what the request says, and with what the shipment has for the rest: a
/// request without tracking cleared the carrier and tracking number of a label bought for it.
/// </summary>
public sealed class ShipmentApiShipTests
{
    [Theory]
    [InlineData(false, null, null, "USPS", "94001")]
    [InlineData(false, "UPS", "1Z999", "UPS", "1Z999")]
    [InlineData(false, null, "1Z999", null, "1Z999")]
    [InlineData(false, "UPS", null, "UPS", null)]
    [InlineData(false, "usps", null, "USPS", "94001")]
    [InlineData(false, null, "94001", "USPS", "94001")]
    [InlineData(true, "UPS", null, "USPS", "94001")]
    [InlineData(true, null, "1Z999", null, "1Z999")]
    public async Task ShipAsync_KeepsTheTrackingTheShipmentHas_UnlessItIsGiven(bool label, string carrier, string number, string expectedCarrier, string expectedNumber)
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1, Carrier = "USPS", TrackingNumber = "94001", Note = "Fragile", LabelUrl = label ? "https://labels.example.com/1.pdf" : null };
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
            service.Object,
            new ShipmentSaver(Mock.Of<ISession>(), Mock.Of<IStore>(), NullLogger<ShipmentSaver>.Instance));

        // Assert
        Assert.Equal((expectedCarrier, expectedNumber, "Fragile"), (details.Carrier, details.TrackingNumber, details.Note));
    }

    /// <summary>
    /// The change is saved before it is answered: someone else changing the shipment at the same moment is a conflict to send
    /// again, not a shipment answered as shipped that wasn't saved.
    /// </summary>
    [Fact]
    public async Task ShipAsync_WhenTheShipmentChangedAtTheSameMoment_AnswersAConflictToRetry()
    {
        // Arrange
        var shipment = new Shipment { ItemId = "shipment-1", OrderId = "order-1", Number = 1 };
        var shipments = new Mock<IShipmentStore>();
        shipments.Setup(store => store.FindByIdAsync("shipment-1", It.IsAny<CancellationToken>())).ReturnsAsync(shipment);
        var service = new Mock<IShipmentService>();
        service.Setup(value => value.ShipAsync(shipment, It.IsAny<ShipmentDetails>(), It.IsAny<CancellationToken>())).ReturnsAsync(ShipmentResult.Success(shipment));
        var session = new Mock<ISession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyException(new Document()));

        // Act
        var answer = await ShipmentApiEndpoints.ShipAsync(
            "shipment-1",
            new ApiShipRequest(),
            new DefaultHttpContext { User = TestSecurity.User("pat") },
            TestSecurity.Granting(ShippingPermissions.FulfillOrders),
            shipments.Object,
            service.Object,
            new ShipmentSaver(session.Object, Mock.Of<IStore>(), NullLogger<ShipmentSaver>.Instance));

        // Assert
        var problem = Assert.IsType<ProblemHttpResult>(answer.Result);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal("concurrency", problem.ProblemDetails.Extensions["code"]);
    }
}
