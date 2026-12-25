using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Inventory",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = InventoryConstants.Features.Inventory,
    Name = "Inventory",
    Description = "Counts how many units of each product and variant are on hand, with a history of every change, under Commerce > Inventory.",
    Category = "Commerce",
    Dependencies =
    [
        CommerceConstants.Features.Foundation,
        ProductConstants.Feature.ModuleId,
        OrchardCoreFeatureIds.Contents,
    ]
)]

[assembly: Feature(
    Id = InventoryConstants.Features.StockAlerts,
    Name = "Back-in-Stock Alerts",
    Description = "Lets shoppers ask to be emailed when a product that's sold out is back in stock, and emails them, once, when it is.",
    Category = "Commerce",
    Dependencies =
    [
        InventoryConstants.Features.Inventory,
        OrchardCoreFeatureIds.Email,
    ]
)]

[assembly: Feature(
    Id = InventoryConstants.Features.PurchaseOrders,
    Name = "Purchase Orders",
    Description = "Orders stock from suppliers and receives it at a location, under Commerce > Purchase Orders.",
    Category = "Commerce",
    Dependencies =
    [
        InventoryConstants.Features.Inventory,
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = InventoryConstants.Features.Api,
    Name = "Inventory API",
    Description = "Gives stock at each location over the commerce JSON API, and lets staff receive, adjust and move it. Enable OpenAPI to document it.",
    Category = "Commerce",
    Dependencies =
    [
        InventoryConstants.Features.Inventory,
    ]
)]

[assembly: Feature(
    Id = InventoryConstants.Features.Requisitions,
    Name = "Purchase Requisitions",
    Description = "Asks for stock to be bought for a quote, a ticket or a customer, turns the requests into purchase orders by supplier, and delivers what arrives, under Commerce > Requisitions.",
    Category = "Commerce",
    Dependencies =
    [
        InventoryConstants.Features.PurchaseOrders,
    ]
)]

[assembly: Feature(
    Id = InventoryConstants.Features.Tracking,
    Name = "Serial and Lot Tracking",
    Description = "Records the serial numbers and lots of stock as it is received, moved between locations and issued, under Commerce > Serial Numbers, and makes serialized units delivered to a customer into assets when Assets is on.",
    Category = "Commerce",
    Dependencies =
    [
        InventoryConstants.Features.Inventory,
        ResourcesConstants.Feature.Area,
    ]
)]
