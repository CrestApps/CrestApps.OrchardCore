# Inventory

Counts how many units of each product and variant are on hand, with a history of every change, under Commerce > Inventory.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Inventory | `CrestApps.OrchardCore.Inventory` | Counts how many units of each product and variant are on hand, with a history of every change, under Commerce > Inventory. |
| Back-in-Stock Alerts | `CrestApps.OrchardCore.Inventory.StockAlerts` | Lets shoppers ask to be emailed when a product that's sold out is back in stock, and emails them, once, when it is. |
| Purchase Orders | `CrestApps.OrchardCore.Inventory.PurchaseOrders` | Orders stock from suppliers and receives it at a location, under Commerce > Purchase Orders. |
| Inventory API | `CrestApps.OrchardCore.Inventory.Api` | Gives stock at each location over the commerce JSON API, and lets staff receive, adjust and move it. Enable OpenAPI to document it. |
| Purchase Requisitions | `CrestApps.OrchardCore.Inventory.Requisitions` | Asks for stock to be bought for a quote, a ticket or a customer, turns the requests into purchase orders by supplier, and delivers what arrives, under Commerce > Requisitions. |
| Serial and Lot Tracking | `CrestApps.OrchardCore.Inventory.Tracking` | Records the serial numbers and lots of stock as it is received, moved between locations and issued, under Commerce > Serial Numbers; serial numbers leave with shipments, counter sales and work order parts and come back with returns; and makes serialized units delivered to a customer into assets when Assets is on, taking the asset an RMM tool already reported with the same serial number. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- Commerce Foundation (`CrestApps.OrchardCore.Commerce.Foundation`, in [`CrestApps.OrchardCore.Commerce`](../CrestApps.OrchardCore.Commerce/README.md)), not the storefront Commerce feature: Inventory and Purchase Orders run on a tenant without the store
- [`CrestApps.OrchardCore.Products`](../CrestApps.OrchardCore.Products/README.md)
- `OrchardCore.Contents`
- `OrchardCore.Email`
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)

The order integration (holds and sales of stock for orders, the expired-holds sweep, the locations orders are fulfilled from and the units a cart's own unpaid orders hold) comes with the Orders feature, in a startup marked `[RequireFeatures(Orders)]`; the API comes with Inventory API and the webhooks with Commerce Webhooks.

## Extension points

- `IInventoryLocationService` (CrestApps.OrchardCore.Inventory.Core): The places stock is kept, in the order orders take units from them.
- `IInventoryService` (CrestApps.OrchardCore.Inventory.Core): Changes stock.
- `IStockLevelHandler` (CrestApps.OrchardCore.Inventory.Core): Reacts once a change to a stock item is committed.
- `IStockLevelObserver` (CrestApps.OrchardCore.Inventory.Core): Hears about every change to a stock item's available units while the change is being made, before it is committed.
- `IPurchaseOrderStore` (CrestApps.OrchardCore.Inventory.Core)
- `ISupplierDirectory`, `IPurchaseOrderHandler`, `IPurchaseOrderReceiptHandler`, `IPurchaseRequisitionService`, `IPurchaseRequisitionAccessService`, `IPurchaseRequisitionDelivery`, `IStockIssueService`, `IStockTransferService`, `IStockUnitTracker`, `IStockIssueObserver`, `IStockReservationObserver` (CrestApps.OrchardCore.Inventory.Core): suppliers, purchase approval (`IPurchaseOrderHandler.OrderingAsync` before an order is ordered, again when an ordered order's terms change, and `ClosedAsync` after one is canceled or a draft deleted), requisitions, holds for a demand, issue of stock and serial and lot tracking.
- `ISupplierPriceService`, `SupplierPricing` (CrestApps.OrchardCore.Inventory.Core): supplier price lists (`SupplierPriceList`), registered with the supplier directory when Accounts is on: the valid price of a supplier for a stock item, quantity and currency, the cheapest supplier, and the prices of a purchase order's or requisition's lines. The `SupplierPrices` recipe step and **Supplier price lists** deployment step import and export the lists.
- and 2 more contracts in the same projects.

## Documentation

See [Inventory](../../CrestApps.Docs/docs/modules/inventory.md) in the technical manual.
