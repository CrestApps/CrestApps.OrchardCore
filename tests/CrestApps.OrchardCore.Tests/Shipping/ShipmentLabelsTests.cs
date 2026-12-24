using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Commerce.Stores;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// The parts of buying a label that moved from <c>ShipmentLabelsAdminController</c> into <see cref="ShipmentLabels"/>.
/// These pin what the label page did before the move: it ships from the shipping settings' address or else the store's;
/// it weighs the shipment's items as the checkout weighed them, plus the box; and it asks the carrier for a parcel in
/// ounces and inches with the order and shipment numbers as the reference.
/// </summary>
public sealed class ShipmentLabelsTests
{
    private static readonly Address _warehouse = new() { Country = "US", Region = "WA", AddressLine1 = "1 Dock St" };
    private static readonly Address _store = new() { Country = "US", Region = "OR", AddressLine1 = "2 Main St" };
    private static readonly Address _customer = new() { Country = "US", Region = "CA", AddressLine1 = "3 Elm Ave" };

    /// <summary>
    /// The shipping settings' ship-from address is used when it is set.
    /// </summary>
    [Fact]
    public async Task GetShipFromAsync_WhenTheSettingsHaveAnAddress_UsesIt()
    {
        // Act
        var shipFrom = await ShipmentLabels.GetShipFromAsync(SiteService(), new ShippingSettings { ShipFrom = _warehouse });

        // Assert
        Assert.Same(_warehouse, shipFrom);
    }

    /// <summary>
    /// Without a ship-from address in the shipping settings, the store's address is used.
    /// </summary>
    [Fact]
    public async Task GetShipFromAsync_WhenTheSettingsHaveNoAddress_UsesTheStores()
    {
        // Act
        var shipFrom = await ShipmentLabels.GetShipFromAsync(SiteService(), new ShippingSettings());

        // Assert
        Assert.Same(_store, shipFrom);
    }

    /// <summary>
    /// The shipment's items are weighed with the weights the checkout used for the version and variant bought, plus
    /// the box, rounded to two places; an item that is not a good weighs nothing.
    /// </summary>
    [Fact]
    public async Task WeighAsync_WeighsTheShipmentsItemsAsTheCheckoutDidPlusTheBox()
    {
        // Arrange
        var cap = new ContentItem { ContentItemId = "cap", ContentItemVersionId = "cap-v1", ContentType = "StoreProduct" };
        cap.Weld(new ShippingPart { Weight = 0.3m, VariantWeights = { ["large"] = 0.4m } });
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetVersionAsync("cap-v1")).ReturnsAsync(cap);
        var orderRates = new ShippingOrderRateService(Mock.Of<IShippingRateService>(), contentManager.Object);
        var order = new Order
        {
            Currency = "USD",
            ShippingAddress = _customer,
            Lines =
            [
                Line("cap", "cap-v1", "large", 3, ProductType.Good),
                Line("cap", "cap-v1", "small", 2, ProductType.Good),
                Line("ebook", "ebook-v1", null, 1, ProductType.Digital),
            ],
        };

        var shipment = new Shipment
        {
            Lines =
            [
                new ShipmentLine { LineId = "caplarge", Quantity = 2 },
                new ShipmentLine { LineId = "capsmall", Quantity = 1 },
                new ShipmentLine { LineId = "ebook", Quantity = 1 },
                new ShipmentLine { LineId = "missing", Quantity = 5 },
            ],
        };

        // Act
        var weight = await ShipmentLabels.WeighAsync(orderRates, shipment, order, new ShippingSettings { PackagingWeight = 0.126m }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1.23m, weight);
    }

    /// <summary>
    /// The carrier is asked for a parcel in ounces and inches, from the ship-from address to the order's, with the
    /// order and shipment numbers as the reference.
    /// </summary>
    [Fact]
    public void BuildRequest_ConvertsTheParcelAndNamesTheShipment()
    {
        // Arrange
        var order = new Order { OrderNumber = "1001", ShippingAddress = _customer };
        var shipment = new Shipment { Number = 2 };

        // Act
        var request = ShipmentLabels.BuildRequest(order, shipment, _warehouse, new ShippingSettings { WeightUnit = WeightUnit.Kilogram }, 2m, 30m, 20m, null);

        // Assert
        Assert.Same(_warehouse, request.From);
        Assert.Same(_customer, request.To);
        Assert.Equal("1001-2", request.Reference);
        Assert.Equal(70.55m, request.Parcel.WeightOunces);
        Assert.Equal(11.81m, request.Parcel.LengthInches);
        Assert.Equal(7.87m, request.Parcel.WidthInches);
        Assert.Null(request.Parcel.HeightInches);
    }

    /// <summary>
    /// A store that weighs in pounds sends pounds as ounces and its inches as they are.
    /// </summary>
    [Fact]
    public void BuildRequest_InPounds_KeepsTheInches()
    {
        // Arrange
        var order = new Order { OrderNumber = "1002", ShippingAddress = _customer };
        var shipment = new Shipment { Number = 1 };

        // Act
        var request = ShipmentLabels.BuildRequest(order, shipment, _warehouse, new ShippingSettings { WeightUnit = WeightUnit.Pound }, 1.5m, 12m, 0m, 4m);

        // Assert
        Assert.Equal(24m, request.Parcel.WeightOunces);
        Assert.Equal(12m, request.Parcel.LengthInches);
        Assert.Null(request.Parcel.WidthInches);
        Assert.Equal(4m, request.Parcel.HeightInches);
    }

    private static ISiteService SiteService()
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<StoreProfileSettings>()).Returns(new StoreProfileSettings { Address = _store });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }

    private static OrderLine Line(string contentItemId, string versionId, string variantId, int quantity, ProductType type)
        => new()
        {
            LineId = contentItemId + variantId,
            ContentItemId = contentItemId,
            ContentItemVersionId = versionId,
            VariantId = variantId,
            Title = contentItemId,
            Quantity = quantity,
            UnitPrice = 10m,
            LineTotal = quantity * 10m,
            ProductType = type,
        };
}
