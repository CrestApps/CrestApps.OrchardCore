---
sidebar_label: Inventory
title: Inventory
description: Stock items per product, variant and location, an append-only ledger of stock movements, and the service that changes stock under a per-item lock.
user_manual:
  - user-manual/commerce/inventory
  - user-manual/commerce/headless-api
---

| | |
| --- | --- |
| **Features** | `CrestApps.OrchardCore.Inventory`, `CrestApps.OrchardCore.Inventory.StockAlerts` (Back-in-Stock Alerts), `CrestApps.OrchardCore.Inventory.PurchaseOrders` (Purchase Orders), `CrestApps.OrchardCore.Inventory.Api` (Inventory API), `CrestApps.OrchardCore.Inventory.Requisitions` (Purchase Requisitions), `CrestApps.OrchardCore.Inventory.Tracking` (Serial and Lot Tracking) |
| **Core** | `CrestApps.OrchardCore.Inventory.Core` |
| **Category** | Commerce |
| **Depends on** | Commerce Foundation (not the storefront Commerce feature), Products, `OrchardCore.Contents` |

The **Inventory** feature counts the units of each product and variant on hand. The counts live outside the content item, as stock items. Every change is a movement in a ledger, and the stock item's count can be rebuilt from the movements.

## Model

This video shows the inventory screens in the admin:

<YouTube video="inventory" title="Video overview of inventory" />

All of these live in the `Inventory` YesSql collection.

- **`StockItem`** (concurrency-checked): `ContentItemId`, `VariantId` (null for a product without variants), `LocationId`, `Sku`, `Title`, `OnHand`, `Reserved`, `Available`, `LowStockThreshold`, `AllowBackorder`, `ReleaseDateUtc`, `Archived`, plus created and modified dates.
  - One stock item covers every location. Its units per location are in `Levels` (`StockLocationLevel`: `LocationId`, `OnHand`, `Reserved`, `Available`), and `OnHand` and `Reserved` are their totals. `GetLevel(locationId)` and `FindLevel(locationId)` read a location's units (`null` is the default location, `InventoryConstants.DefaultLocationId`, `default`). An item counted before there were locations has all its units at the default location: `NormalizeLevels()` puts any difference between the totals and the levels there, and `SumLevels()` sets the totals after a level changed.
  - `Available` is `OnHand` minus `Reserved`.
  - `ReleaseDateUtc` comes from the product's **Ships from** date and makes a backorder a pre-order until then.
  - `StockItemIndex` maps the product, variant and location, the normalized SKU and title, `OnHand`, `Available`, `IsLow` (`Available <= LowStockThreshold`), `AllowBackorder` and `Archived`.
- **`StockMovement`** (append-only): `StockItemId`, `Kind`, `Quantity` (signed), `OnHandAfter`, `Reason`, `OrderId`, `ReferenceType` and `ReferenceId` (what else the movement was for, such as a work order), `LocationId` (`null` for the default location), `PurchaseOrderId`, `ActorId`, `ActorName`, `Utc`. `StockMovementIndex` maps the stock item, kind, order, reference and time.
  - `Kind` is one of `Received`, `Adjusted`, `Counted`, `Sold`, `Returned`, `Transferred` or `Consumed`. Sold and returned movements come with checkout reservations; a transfer is a movement out of one location and one into the other; consumed units were used up, such as parts fitted on a work order.
- **`InventoryPart`** (attachable): `TrackInventory` (default true), `AllowBackorder`, `LowStockThreshold` (null for the site default), `ReleaseDateUtc` (the **Ships from** date, kept as noon UTC on the day so it reads as the same day in any time zone).
- **`StockReservation`**: `StockItemId`, `OrderId`, `LocationId`, `Quantity`, `ReturnedQuantity` (units of the sale returned so far), `Status` (`Held`, `Committed`, `Released`), `ExpiresUtc`, `ReleaseReason`. `StockReservationIndex` maps the stock item, order, status and expiry. A committed reservation is also what keeps an order's sale from being recorded twice.
- **`StockLocation`**: a place stock is kept. Its `ItemId` is the location id; `Name`, `Address`, `ShowToShoppers` (whether guests see the location and its stock through the availability API; `false` by default, so a location, an existing one included, is staff information until the store ticks **Show to shoppers**), `Position` (the order orders take units from the site's locations), and `OwnerKind` and `OwnerId` for a location another record owns, such as a van (`Asset`). `StockLocationStore.FindByOwnerAsync` finds an owner's location.
- **`InventorySettings`** (**Settings** → **Commerce** → **Inventory**): `DefaultLowStockThreshold` (5) and `HoldMinutes` (60). Its `Locations` list is from before locations had a store: a migration step moves them into the store with their ids and order, and the settings page edits the site's own locations (up to 50) in the store.

## Services

- **`IInventoryService`** returns a `StockChangeResult`. Its error is `NotFound`, `InvalidQuantity`, `Busy` (someone else changed the same item at the same moment) or `NotEnoughAtLocation` (a transfer of more than the location has available, or to itself).
  - `AdjustAsync(stockItemId, kind, quantity, reason, actor)` takes `Received` with a positive quantity, or `Adjusted` with any non-zero quantity. `AdjustAsync(stockItemId, locationId, kind, …)` does it at a location.
  - `SetCountAsync(stockItemId, count, reason, actor)` records a `Counted` movement holding the difference. A count that matches is recorded too, so the history shows when stock was last checked. `SetCountAsync(stockItemId, locationId, count, …)` counts one location.
  - `TransferAsync(stockItemId, fromLocationId, toLocationId, quantity, reason, actor)` moves available units between locations; the total on hand doesn't change.
  - `ReceiveAsync(stockItemId, locationId, quantity, purchaseOrderId, reason, actor)` records units of a purchase order received at a location.
  - `RebuildAsync(stockItemId)` sets `OnHand` to the sum of the item's movements.
- **Where units come from.** An order's units of an item come from one location that has them all: the one the order asked for (`StockRequest.LocationId`, such as a pickup shop's stock location), then the locations in their listed order, then any location no longer listed that still holds units. Failing that, from each in turn; units no location has (a backorder) are owed by the first. Units held before the buyer chose where the order is fulfilled from are sold from that location when it has them, and units go back to the location they were sold from.
- `ConsumeAsync(stockItemId, locationId, quantity, referenceType, referenceId, reason, actor)` uses units up at a location, refusing more than it has available (`NotEnoughAtLocation`), with a `Consumed` movement that says what they were for.
- **`IInventoryLocationService.GetLocationsAsync()`** lists the locations in the order orders take units from them: the site's own, then those owned by other records, then any still in the settings; the default location, named *Main location* until it's renamed, is first when it isn't stored. `InventoryLocationService` also gives the Orders module's `IFulfillmentLocationProvider` the site's own locations only, registered when Orders is on, so Shipping offers them as a pickup location's **Stock comes from** and a van never fulfills an order.
- **Reservations.**
  - `ReserveAsync(orderId, lines, expiresUtc)` holds every counted line or none: a line short of available units, on an item that doesn't allow backorders, returns a `StockShortage` and holds nothing. Uncounted products are skipped, and an item the order already holds isn't held again.
  - `RenewHoldsAsync(orderId, lines, expiresUtc)` keeps an order's holds for a payment that's starting: holds still on time last until `expiresUtc`, and holds past their time are let go and held again only when the units are still there, all or none: a shortage holds none of what was let go and returns the `StockShortage`s.
  - `CommitAsync(orderId, lines)` sells what the order holds: `Reserved` and `OnHand` go down and a `Sold` movement records the order. A line with no hold left (expired, or the order was replaced) is sold anyway, since the buyer paid, and the result's `Shortages` lists each such line that was short of available units, on an item that doesn't allow backorders: it's sold over what was left. The Inventory order handler reports those lines to staff and records them as a `SoldWithoutStock` payment issue under **Commerce > Payment Issues**, so staff get more in or cancel and refund the order. An item already sold for the order is skipped, so a retried completion sells nothing twice.
  - `ReleaseAsync(orderId, reason)` releases what the order still holds. `ReleaseExpiredAsync(take)` releases holds past `ExpiresUtc`.
- **Units of work.** Every method works in the caller's YesSql session and is committed with the caller's work.
  - Stock items are concurrency-checked: when two changes to one item race, the later commit throws `ConcurrencyException` and keeps nothing.
  - A separate unit of work isn't used. On SQLite, which allows one writer, it would wait for the caller's open transaction while the caller waits for it.
- **`InventoryProductSynchronizer.SyncAsync(contentItemId, product, typeHasInventory, settings)`** keeps a product's stock items in step with it:
  - one stock item per variant, or one for a product without variants;
  - each item gets the SKU (the variant's, else the product's), the title (`Product (Variant)`), the threshold (the product's, else the site default) and the backorder flag;
  - items of removed variants, and of products no longer tracked or gone, are archived, never deleted; a variant that comes back is unarchived.

  A product saved before its type had the part is counted with the part's defaults.
- **`InventoryContentHandler`** notes products as they are updated, published, imported or removed. A deferred task then has `InventorySyncService` sync them against their latest version, so stock can be counted before a product is published.
- **`InventorySyncService.SyncAllAsync()`** syncs every product whose type has the part. It runs from **Find products to count** and when the default threshold changes. `SyncAsync` returns whether a stock item was added or archived; the products for which one was have their search records refreshed through Products' `IProductSearchIndexRefresher`, when Product Listing is on.

## Stock levels

A stock item's level is `StockLevel.InStock` (more than the threshold available), `Low` (some, up to the threshold) or `Out` (none).

- **`IStockLevelObserver`** hears every change to an item's available units as `DefaultInventoryService` makes it, with the units available before. The module's `StockLevelTracker` notes the first one per item and schedules a deferred task.
- **`IStockLevelHandler`** is told after the work is committed, in a scope of its own. `StockLevelDispatcher` reads each item again and calls `AvailableChangedAsync` when its available units changed (a default method that does nothing) and `ChangedAsync` when its level changed, so a change that was rolled back raises nothing, and one failing handler doesn't stop the others. `StockLevelChangedContext` has the item, `PreviousAvailable`, `PreviousLevel`, `Level`, and `RanLow` (it dropped to low or out), `SoldOut` and `BackInStock`.
- Handlers in the module:
  - `LowStockNotificationHandler` (with **Notifications**) sends `RanLow` changes to the enabled users of `InventorySettings.LowStockNotificationRoles`, at most 100.
  - `LowStockWorkflowHandler` (with **Workflows**) triggers `LowStockEvent` with the product as `ContentItem`, `StockItem`, `StockItemId`, `ContentItemId`, `VariantId`, `Sku`, `Title`, `Available`, `LowStockThreshold` and `SoldOut`, correlated by the stock item id.
  - `StockSearchIndexHandler` (with **Product listing**) refreshes the product's search record when it sold out or came back.

## Listings

With Product Listing on, `InventorySearchDocumentContributor` writes the built-in attribute `ProductAttributeKeys.InStock` (`Product.InStock`) to each product's search record: `true` when any variant has available units, or no `IProductAvailabilityProvider` counts the product; `false` otherwise, backorders included. Listings offer it as the automatic *In stock* toggle filter (URL key `in-stock`), which shows only when a record says `true`, so it stays hidden on sites that don't count stock.

## Import, export and recipes

- **`StockCsv`** writes and reads the CSV: `Sku`, `Title`, `ContentItemId`, `VariantId`, `OnHand`, `Reserved`, `Available`, `LowStockThreshold`. Reading finds columns by name in any case; it needs `OnHand` and `Sku` or `ContentItemId`, and handles quoted values over several lines.
- **`StockCountImporter`** applies `StockCountRow`s as counts in the caller's unit of work. A row is matched by `ContentItemId` and `VariantId`, else by SKU (`IStockItemStore.FindBySkuAsync`, which finds nothing when two items share it). It returns how many were counted and unchanged, and a `StockCountProblem` per row it couldn't apply: `NotFound`, `InvalidCount`, `Duplicate` or `TooManyRows`.
- **Admin.** `inventory/export` downloads the CSV with a byte order mark; `inventory/import` (Manage inventory) applies a file of up to 2 MB and 10,000 rows, and discards every count when any row has a problem.
- **Recipe step `Stock`** (`StockStep`): `Items` with `Sku` or `ContentItemId` and `VariantId`, and `OnHand`. Products named by id that aren't counted yet are synced first. Rows it can't apply are recipe errors.

  ```json
  {
    "name": "Stock",
    "Items": [
      { "Sku": "MUG", "OnHand": 24 },
      { "ContentItemId": "4rgryp179mr10m6yvbt42xym8n", "VariantId": "4ydepe37jp6sn68kq7pvr4dh5d", "OnHand": 5 }
    ]
  }
  ```

- **Deployment step `Stock`** (`StockDeploymentStep`, *Commerce*) exports every item that isn't archived with its ids, SKU and `OnHand`.
- **Recipe step `StockLocations`** (`StockLocationsStep`): the store's own `Locations`, each with `Name`, an optional `Address`, `ShowToShoppers` (`false` when left out) and its `Position`. A location keeps the `ItemId` it is given, such as `default`, so stock, registers and movements keep pointing at it; one without an id is matched by its name. A location without a name is a recipe error. Run it before `Stock`. The **Stock locations** deployment step (`StockLocationsDeploymentStep`, *Commerce*) writes them in order. Locations another module owns (`OwnerKind`), such as a technician's van, are left out: that module keeps them.

  ```json
  {
    "name": "StockLocations",
    "Locations": [
      { "ItemId": "default", "Name": "Main warehouse", "Address": "1 Dock Rd", "Position": 1 },
      { "ItemId": "4sl00000000000000000000001", "Name": "Downtown store", "ShowToShoppers": true, "Position": 2 }
    ]
  }
  ```

- **Content Transfer.** `InventoryPartContentImportHandler` adds the `InventoryPart_*` columns: `TrackInventory`, `AllowBackorder`, `LowStockThreshold`, `ShipsFrom`, `Stock` (available, for a product without variants) and `VariantStock` (each variant's, by SKU or options, such as `TEE-S=4; M / Red=2`). Counts are set once the import has saved the product (`InventoryCountApplier`, in a deferred task after the stock items are synced), keeping the units unpaid orders hold on hand besides them.

## Orders

Inventory runs without the store: its feature depends on Commerce Foundation and Products, never on the storefront Commerce feature, so a tenant can count stock and receive purchase orders with no Orders, Carts or Checkout. Everything that reads orders is registered by `OrdersStartup`, marked `[RequireFeatures(Orders)]`: the order event handler below, the expired-holds sweep, and the Orders module's `IFulfillmentLocationProvider` (the site's own locations). The availability provider counts a cart's own unpaid holds only when the Orders feature registers `IOrderStore`.

With Orders enabled, `InventoryOrderEventHandler` (an `IOrderEventHandler`) ties stock to orders:

- **Created:** reserves the order's lines for `HoldMinutes`. A shortage refuses the order with a message for the buyer: *Only 1 of Mug left. Lower the quantity to check out.* or *Mug is out of stock. Remove it to check out.*
- **Paid:** sells them in the checkout's own unit of work. A concurrent change to the same item rolls the completion back, and the checkout's reconciliation sweep retries it. A line sold over what was left (its hold ran out and the units were bought or counted away meanwhile) is reported with `OrderPaidContext.ReportOversold`, so Orders notes the order and tells staff (see [Carts and Orders](carts-and-orders.md)).
- **Canceled:** releases them, and when the store asks, puts back what a paid order sold.
- **Refunded:** when the store refunds everything and asks for it, puts back what the order sold.
- **Lines changed** (a store's draft order edited): releases the old hold and holds the new lines for `HoldMinutes`, all or none; a shortage refuses the change and keeps the old lines.
- **Returned** (the Orders module's Returns feature): puts the lines the store ticked back into stock, bundles as their parts, at the location chosen or where they were sold from.

`IInventoryService.RestockAsync(orderId, reason, actor)` returns an order's sold units to stock with a `Returned` movement per item, once: the reservation is marked `Returned`, so asking again changes nothing. `RestockAsync(orderId, lines, locationId, reason, actor)` returns some units, never more of an item than the order bought and hasn't returned yet (`StockReservation.ReturnedQuantity`), and returns how many went back.

**Before the buyer pays**, `InventoryHoldPaymentGate` (an `ICheckoutPaymentGate`, with Checkout on) renews the order's holds for `HoldMinutes` with `RenewHoldsAsync`, before any provider is charged. When a hold ran out and its units are gone, the payment is refused with *The time we held your items for ran out, and they're no longer all available. Mug is out of stock. You weren't charged.* The holds are committed there, in a scope of their own, and a hold is saved with a concurrency check: when the expired holds sweep, or another order, changed the same hold or stock at that moment, the payment is refused with *The stock of your items changed just as you paid, so the payment wasn't started. Please try again. You weren't charged.*, and the next try reads the stock as it is. A paid or canceled order is left alone.

`ExpiredStockHoldsBackgroundTask` releases expired holds every five minutes, up to 500 per run. The cart's **Checkout** commits the order, and what it holds, before the checkout starts, and turns a concurrency conflict into *Someone else is buying the same items right now.* An item's admin page lists the orders holding it.

## Ask an assistant

<YouTube video="ai-agents-catalog-inventory-and-marketing" title="Video of asking the Inventory Agent about stock" start={162} end={214} />

The **Inventory agent** tells what is on hand, held and available to sell, adjusts the stock with your reason, moves stock between locations and works purchase orders: ask how many of a product are in stock, or to record a delivery. Tick it on the profile; the role needs **Access AI agent - Inventory Agent**.

## Reports

With the [Reports](reports.md) feature on, **Stock on hand** (under **Reports** → **Commerce**, permission `ViewInventory`) lists every counted item with its units on hand, held and available, out of stock and low first, with totals. It shows stock as it is when it runs.

## Report Builder data source

Inventory exposes its records to the [Report Builder](report-builder/data-sources.md) and to Orchard Core data pipelines as the **Inventory** data source (`Inventory`). The data source is registered when **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) is enabled, which the Report Builder needs. Inventory registers the stock items, stock levels, stock movements, stock reservations and locations data sets; **Purchase orders** adds the purchase orders and purchase order lines, and **Back-in-Stock Alerts** adds the alerts. A data set whose feature is off is not listed.

Every data set needs **View inventory** (`ViewInventory`), the permission of the Inventory and Purchase orders screens and of the stock reports (**Manage inventory** implies it). A report without a user reads nothing. Each data set reads its newest records first, a page at a time. Identifier fields reference the data sets they point to, so the builder joins them: a `StockItemId` joins **Stock items**, a `LocationId` joins **Locations**, an `OrderId` joins the **Orders** data source's orders, a product or variant ID joins the **Products** data source, and a user ID joins **Users**. A location that a record leaves empty is the default location (`default`).

| Data set | Name | Registered by | Main date | One row per |
| --- | --- | --- | --- | --- |
| **Stock items** | `StockItems` | Inventory | None | Product or variant whose stock is counted, with its units at every location together |
| **Stock levels** | `StockLevels` | Inventory | None | Product or variant at a location |
| **Stock movements** | `StockMovements` | Inventory | `Utc` | Change to the units on hand of a stock item |
| **Stock reservations** | `StockReservations` | Inventory | None | Hold of units for an order |
| **Locations** | `Locations` | Inventory | None | Place stock is kept, from the Inventory settings |
| **Purchase orders** | `PurchaseOrders` | Purchase Orders | `CreatedUtc` | Order of stock from a supplier |
| **Purchase order lines** | `PurchaseOrderLines` | Purchase Orders | `PurchaseOrderCreatedUtc` | Stock item a purchase order asks for |
| **Back-in-stock alerts** | `StockAlerts` | Back-in-Stock Alerts | `CreatedUtc` | Request to be emailed when a product is back in stock |

Stock is a snapshot of the moment the report runs, so the stock items and stock levels have no main date. The index of the stock reservations holds no date the hold was made, so they have no main date either. The data sets with one row per record group simple reports in the database, for the fields their index holds; the stock levels, purchase order lines and locations are grouped by the report itself. See [Large data](report-builder/large-data.md).

### Stock items

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Stock item ID | Identifier. |
| `ProductId` | Product ID | References the **Products** data set. |
| `VariantId` | Variant ID | References the **Variants** data set; empty for a product without variants. |
| `Sku`, `Title` | SKU, Item | As the lists show them. |
| `Archived` | Archived | The product or variant is gone or no longer counted. |
| `OnHand`, `Reserved`, `Available` | On hand, Held for orders, Available | Every location together. Available is below zero when backorders were sold. |
| `LowStockThreshold` | Low-stock threshold | The item's reorder point: its own threshold, or the site's default. |
| `StockStatus` | Stock status | `InStock`, `Low` or `Out`. |
| `IsLow`, `IsBackordered`, `AllowBackorder` | Low, Backordered, Takes backorders | |
| `ReleaseDateUtc` | Ships from | The release date that makes a backorder a pre-order. |
| `CreatedUtc`, `ModifiedUtc` | Created, Last changed | |

### Stock levels

| Field | Display name | Notes |
| --- | --- | --- |
| `StockItemId` | Stock item ID | References **Stock items**. |
| `LocationId` | Location ID | References **Locations**. |
| `ProductId`, `VariantId`, `Sku`, `Title`, `Archived` | Product ID, Variant ID, SKU, Item, Archived | From the stock item. |
| `OnHand`, `Reserved`, `Available` | On hand, Held for orders, Available | At the location. |

An item counted before there were locations has its units at the default location, and so has any part of its totals that no location accounts for, as on the item's admin page.

### Stock movements

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Movement ID | Identifier. |
| `StockItemId` | Stock item ID | References **Stock items**. |
| `LocationId` | Location ID | References **Locations**. |
| `Kind` | Kind | `Received`, `Adjusted`, `Counted`, `Sold`, `Returned` or `Transferred`. |
| `Quantity` | Change in units | Positive when units came in, negative when they went out. |
| `OnHandAfter` | On hand after | |
| `Utc` | Date | Main date. |
| `Reason` | Reason | |
| `OrderId` | Order ID | References the **Orders** data set; set for sales and returns. |
| `PurchaseOrderId` | Purchase order ID | References **Purchase orders**; set for units received for one. |
| `ActorId`, `ActorName` | Changed by user ID, Changed by | The user ID references **Users**. |

### Stock reservations

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Reservation ID | Identifier. |
| `StockItemId` | Stock item ID | References **Stock items**. |
| `OrderId` | Order ID | References the **Orders** data set. |
| `LocationId` | Location ID | References **Locations**. |
| `Status` | Status | `Held`, `Committed`, `Released` or `Returned`. |
| `Quantity`, `ReturnedQuantity` | Units, Units returned | |
| `ReleaseReason` | Release reason | Why a hold ended without a sale. |
| `CreatedUtc`, `ExpiresUtc`, `ModifiedUtc` | Held, Hold expires, Last changed | |

### Locations

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Location ID | Identifier. The orders and returns of the **Orders** data source join here. |
| `Name`, `Address` | Location, Address | |
| `Position` | Order taken from | The place of the location in the order orders take units from, from 1. |
| `IsDefault` | Default location | |

### Purchase orders

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Purchase order ID | Identifier. |
| `Number`, `Status` | Purchase order number, Status | Status is `Draft`, `Ordered`, `PartiallyReceived`, `Received` or `Canceled`. |
| `Supplier`, `SupplierEmail` | Supplier, Supplier's email | |
| `LocationId` | Location ID | References **Locations**. |
| `OwnerId`, `Author` | Started by user ID, Started by | The user ID references **Users**. |
| `LineCount`, `Ordered`, `Received`, `Outstanding` | Lines, Units ordered, Units received, Units to come | |
| `Currency` | Currency | The purchase order's currency. |
| `Total`, `ReceivedCost` | Total cost, Cost received | In the purchase order's currency. |
| `CreatedUtc`, `OrderedUtc`, `ExpectedUtc`, `ReceivedUtc`, `ModifiedUtc` | Started, Ordered, Expected, Received, Last changed | Started is the main date. |

The note of a purchase order is never exposed.

### Purchase order lines

| Field | Display name | Notes |
| --- | --- | --- |
| `PurchaseOrderId` | Purchase order ID | References **Purchase orders**. |
| `PurchaseOrderNumber`, `PurchaseOrderStatus`, `Supplier` | Purchase order number, Purchase order status, Supplier | From the purchase order. |
| `LocationId` | Location ID | References **Locations**. |
| `Currency` | Currency | The purchase order's currency. |
| `PurchaseOrderCreatedUtc`, `PurchaseOrderReceivedUtc` | Purchase order started, Purchase order received | Purchase order started is the main date. |
| `LineId`, `Position` | Line ID, Line number | |
| `StockItemId` | Stock item ID | References **Stock items**. |
| `Title`, `Sku` | Item, SKU | |
| `Ordered`, `Received`, `Outstanding` | Units ordered, Units received, Units to come | |
| `UnitCost`, `LineTotal` | Unit cost, Line cost | In the purchase order's currency. |

### Back-in-stock alerts

| Field | Display name | Notes |
| --- | --- | --- |
| `ItemId` | Alert ID | Identifier. |
| `StockItemId` | Stock item ID | References **Stock items**. |
| `ProductId`, `VariantId` | Product ID, Variant ID | Reference the **Products** data source. |
| `Waiting` | Waiting | The email has not gone out yet. |
| `CreatedUtc`, `SentUtc` | Asked, Emailed | Asked is the main date. |

Like the item's admin page, which shows only how many shoppers wait, the alerts never expose who asked: neither the email address nor the user.

## Reports to adapt

The **Reports: inventory reports to adapt** recipe (`InventoryReportBuilderReports`) turns on the Report Builder and adds reports built from these data sets, in the **Store** report group. They show the units of each item that the built-in stock reports show, so you can open one in the builder, change it, and save it as your own. The person who runs the recipe owns them, and they read with that person's access.

| Report | Built from | Matches the built-in report |
| --- | --- | --- |
| Stock on hand | **Stock items** that are not archived, the fewest units available first | Stock on hand |
| Stock movements | **Stock movements** of the last 30 days, joined to **Stock items** and grouped by item, with calculated fields for the units received, sold, returned and corrected | Stock movements |

The built-in **Stock on hand** report also counts the items, and the items that are out of stock or low. The built-in **Stock movements** report also counts the items that moved and the items that run out within 14 days, and shows the days of stock left at the period's rate of sale. A designed report that lists each item does not also count the items, and it does not know the length of its period, so these figures stay built-in only.

## Availability

`InventoryAvailabilityProvider` implements Products' `IProductAvailabilityProvider`. It answers from the stock items, every location together: `Available`, `AllowBackorder` and `LowStockThreshold` for each product or variant, and `ReleaseDateUtc` while the item's release date is to come, which makes a backorder `ProductAvailabilityStatus.Preorder`. A product asked about as a whole gets each of its variants. When the request names a cart (`ProductAvailabilityRequest.CartId`), the units held by that cart's unpaid orders (`IOrderStore.ListUnpaidByCartAsync`) are added back, so a buyer's own hold counts as theirs. Products that aren't counted are left out of the answer and can always be bought.

With **Product Bundles** on, `BundleAvailabilityProvider` answers for bundles before the stock items: the most bundles the counted parts can make, from `ProductBundleIndex`, taking backorders when every counted part does. `InventoryOrderEventHandler` holds, sells and restocks a bundle line's parts (`OrderLine.BundleItems`) rather than the bundle, and `BundleSearchIndexHandler` refreshes the search records of the bundles a product is in when it sells out or comes back.

## API

The **Inventory API** feature (`CrestApps.OrchardCore.Inventory.Api`) maps into the commerce JSON API at `api/commerce/v1`:

- `GET products/{id}/availability`, for guests: the product's or a variant's stock status at each location, with the count only when it's low. A caller without **View inventory** gets only the store's own locations marked **Show to shoppers** (`ShowToShoppers`), so warehouses and vans aren't listed; staff with **View inventory** get every location. Pickup points are Shipping's (**Settings** → **Commerce** → **Shipping**, `ShippingSettings.PickupLocations`); a pickup point's stock location is listed to shoppers only when it is shown to them.
- `inventory` and `inventory/{stockItemId}` with **View inventory**, and `receive`, `adjust`, `count` and `transfer` under it with **Manage inventory**, through `IInventoryService`. Each change is committed in the request; a collision with a checkout changing the same stock answers `409` with the code `concurrency`.

See [Commerce API](commerce-api.md) for the endpoints, the conventions they share, and how apps sign in, and [Headless commerce API](../user-manual/commerce/headless-api.md) in the User Manual for setting it up in the admin.

## Admin

- **Commerce** → **Inventory** (`inventory`, `InventoryAdminController`) lists stock items, fewest available first.
  - Search matches the start of the SKU or title. Filters: *Low stock*, *Out of stock*, *Backordered*.
  - Each item's page (`inventory/{stockItemId}`) shows its counts and paged movement history, with forms to receive or adjust, count, and recount from history. With more than one location it shows the units by location, the receive, adjust and count forms ask for a location, and `inventory/{stockItemId}/transfer` moves units between them.
  - **Export CSV** and **Import CSV** download and apply counts.
- **Product editor.** The Inventory part sets the policy, and shows each variant's availability with a link to its page.

## Permissions

| Permission | Allows |
| --- | --- |
| **Manage inventory** | Changing stock, finding products to count, and the Inventory settings (registered for the `inventory` settings group, so it opens that page without **Manage settings**). Implies **View inventory**. |
| **View inventory** | Listing stock and reading its history. |

Administrators have both by default.

## Back-in-stock alerts

The **Back-in-Stock Alerts** feature (`CrestApps.OrchardCore.Inventory.StockAlerts`, needs `OrchardCore.Email`) keeps `StockAlert` records (`StockItemId`, `ContentItemId`, `VariantId`, `Email`, `UserId`, `CreatedUtc`, `SentUtc`; `StockAlertIndex` with `Waiting`) in the `Inventory` collection.

- `StockAlertDisplayDriver` renders the `StockAlertForm` shape in the `ProductAction` display of a product's own page, under **Add to cart**, when one of its counted items is out of stock and doesn't take backorders; for a product with variants it shows while a sold-out variant is picked.
- `POST stock/alerts` (`StockAlertSubscribe`) records a request through `StockAlertService.SubscribeAsync`, refusing an item that can be bought and taking a repeat of a waiting request as done. It's limited to 10 requests per email a day (`MaxPerEmailPerDay`) and 20 per IP an hour, and answers JSON when asked.
- `BackInStockAlertHandler`, an `IStockLevelHandler`, emails the item's waiting requests oldest first when `BackInStock`, up to 500 per restock (`MaxPerRestock`), and marks each sent. The product's link is built from the site's base URL.
- `StockAlertPersonalDataContributor` exports a person's requests (by email or user id) with their commerce data and deletes them when the data is anonymized.

## Purchase orders

The **Purchase orders** feature (`CrestApps.OrchardCore.Inventory.PurchaseOrders`) adds **Commerce** → **Purchase orders**. A `PurchaseOrder` (`Inventory` collection, `PurchaseOrderIndex` on number, supplier, status, location and dates) has a `Number` (such as `PO-261019-K3QZ7`: the date and five characters made from the purchase order's place in the `Inventory.PurchaseOrder` series of the shared `INumberSequence`, so two purchase orders never share a number), `Supplier`, `SupplierEmail`, the `LocationId` received at, `Currency`, `ExpectedUtc`, `Note`, `Lines` (`PurchaseOrderLine`: `StockItemId`, title, SKU, `Ordered`, `Received`, `UnitCost`) and a `Status`: `Draft`, `Ordered`, `PartiallyReceived`, `Received` or `Canceled`.

- `PurchaseOrdersAdminController` (`purchase-orders`, viewing with `ViewInventory`, changes with `ManageInventory`) lists them through an `AdminList` with a status filter and search by number or supplier, and creates (optionally from the location's low-stock items, each up to twice its threshold), edits, marks ordered, receives, cancels and deletes drafts. Lines can be added and removed only while it's a draft. Items are found through `Admin/api/crestapps/inventory/stock-items/search`.
- `PurchaseOrderReceiver.ReceiveAsync(order, quantities, actor)` receives units of its lines at its location through `IInventoryService.ReceiveAsync`, never more than are still to come, with the order's number as the movement's reason, and marks it received once nothing is.

The supplier isn't emailed.

### Suppliers

A supplier is an account. With the **Accounts** feature on, Purchase Orders adds the `SupplierPart` (`Inventory.Core`: `IsSupplier`, `SupplierCode`, `OrderEmail`, `AccountNumber`, `LeadTimeDays`, `Currency`) to the `Account` type and a **Supplier** tab to the account's editor and page; the page shows the supplier's details and its newest purchase orders to those with `ViewInventory`. `SupplierIndex` (published accounts whose part says they are suppliers: account id, name, code) feeds `ISupplierDirectory` (`ListAsync`, `FindAsync`).

`PurchaseOrder.SupplierAccountId` (indexed, `PurchaseOrderMigrations` step 3) names the supplier's account. The purchase order editor offers **Supplier account** when the directory is registered; choosing one copies the account's name into `Supplier`, its order e-mail into `SupplierEmail` when that is empty, and, on a new purchase order without a date, expects the stock after its lead time. An account that isn't a supplier is refused. Without Accounts, `Supplier` stays a name typed by hand. `IPurchaseOrderStore.ListBySupplierAccountAsync` lists a supplier's newest purchase orders. The **Suppliers** data set (`Suppliers`, needs `ViewInventory`) lists the suppliers, and the **Purchase orders** data set gains `SupplierAccountId`, which joins it. Account workflow events, recipes and deployments cover the supplier part, since it is part of the account content item.

### Supplier price lists

With the **Accounts** feature on, each supplier has a price list: what it charges the business, in its currency. A `SupplierPriceList` (`Inventory.Core`, `Inventory` collection, concurrency-checked, one per supplier) has the `SupplierAccountId`, the `Currency` (the supplier part's `Currency`, else the currency new purchase orders start with) and `Prices` (`SupplierPrice`):

- `ProductId` and `VariantId` (none for every variant of the product; a variant's own price wins), with the `Sku` and `Title` copied for display.
- `MinQuantity` (one or more): a quantity break. The price with the highest starting quantity not above the quantity bought applies.
- `UnitCost`, in the list's currency.
- `ValidFrom` and `ValidTo`: pure dates, both included, either left empty for no start or end.
- `LeadTimeDays`: days to deliver at this price, else the supplier's `SupplierPart.LeadTimeDays`.

`SupplierPriceListIndex` (one row per list) finds a supplier's list and `SupplierPriceIndex` (one row per product a list prices) finds the lists that price a product (`SupplierPriceListMigrations`). The account editor's **Supplier** tab gains a **Price list** card for those with `ManageInventory`: one row per price, added and removed with the repeater, the item picked from the stock items. The account's page shows the prices to those with `ViewInventory`. Deleting the account deletes its list.

`SupplierPricing.Find(list, productId, variantId, quantity, currency, day)` returns the price that applies, or none: a list in another currency gives none, since costs are never converted. `ISupplierPriceService` (Inventory.Core, registered with the supplier directory) reads it for published suppliers on the day in the site's time zone:

- `QuoteAsync(supplier, item, quantity, currency)` gives a `SupplierQuote` with the price, if any, and the lead time (the price's, else the supplier's).
- `FindCheapestAsync(item, quantity, currency)` gives the supplier with the lowest valid price; on a tie the one that delivers soonest, then by name.
- `PriceOrderAsync(order, before)` prices a draft purchase order's lines from its supplier account, a quantity break counting every unit of the item on the order. With a snapshot of the lines from before a change (`SupplierPricing.Snapshot`), a new line without a cost takes its price, and a line whose quantity changed while its cost was still the price for the old quantity takes the price for the new one; a cost the buyer typed is kept. Without one, every line takes its price.
- `PriceRequisitionLineAsync(requisition, line, item)` gives a requisition line its supplier's price. A line without a supplier first takes the supplier with the lowest valid price.

Where prices apply:

- **Purchase orders**: an item added on the page or by the `savePurchaseOrder` AI tool starts at the supplier's price, and changing its quantity follows the quantity breaks. A new purchase order started with the low-stock items prices them and, without a date given, expects the stock after the longest lead time.
- **Requisitions**: an item added starts at its supplier's price for its quantity and the requisition's currency; an item without a usual supplier is given the supplier with the lowest valid price. A requisition made from an estimate's hardware section does the same, the price replacing the estimate's cost.
- **Purchase orders from requisitions**: `CreatePurchaseOrdersAsync` gives a line without a supplier the supplier with the lowest valid price, prices each order line (a line no price applies to keeps the requisition's estimate) and expects the stock after the longest lead time of its lines.

The buyer can change every cost afterwards. The `SupplierPriceListHandler` rules hold for the editor and the recipe step alike: a supplier, a three-letter currency, at most 2,000 prices, each for a product (or a SKU counted in stock, which gives the product and variant) at a cost of zero or more from one unit or more, a last day not before the first, a lead time from 0 to 365 days, and no two prices for the same product or variant from the same quantity for the same first and last days.

The `SupplierPrices` recipe step (`PriceLists` list) creates or replaces lists, matched by `ItemId`, else by `SupplierAccountId`, so importing a supplier's list again replaces its prices; a price can name its product by `Sku` alone. Import the supplier accounts and stock items first. The **Supplier price lists** deployment step (`SupplierPricesDeploymentStep`, *Inventory*) exports every list.

```json
{
  "name": "SupplierPrices",
  "PriceLists": [
    {
      "SupplierAccountId": "4k9v2c8q7w3m5n6b1x0z2y3a4d",
      "Currency": "USD",
      "Prices": [
        { "Sku": "FW-100", "UnitCost": 600 },
        { "Sku": "FW-100", "MinQuantity": 10, "UnitCost": 560, "LeadTimeDays": 7 },
        { "Sku": "SW-24", "UnitCost": 210, "ValidFrom": "2027-01-01", "ValidTo": "2027-12-31" }
      ]
    }
  ]
}
```

Price lists are not imported from CSV files: the module's CSV import counts stock, and Content Transfer and Data Pipelines import content items, which price lists are not. Convert a supplier's file into the recipe step above instead.

### Purchase approval

When **Approvals** is on, Purchase Orders registers the `PurchaseOrder` approval type (conditions: amount) and an `IPurchaseOrderHandler`. **Mark as ordered** first puts an order without a currency in the site's (`IPurchaseCurrencyProvider`: the currency of new documents, else the store's, else the first managed one) and refuses one in a currency the site doesn't manage, since a policy of a currency would match neither. A purchase order made from a requisition without a currency gets the same one. It then runs every `IPurchaseOrderHandler.OrderingAsync`; the approval handler resolves the policy for the order's total and currency (`IApprovalPolicyResolver`), and when one serves it the order becomes `PendingApproval` (*Waiting for approval*) and the request is made after the save, in a deferred task. Approving it orders it (`OrderedUtc` set); rejecting or withdrawing it sends it back to a draft. Without a policy, or without Approvals, the order is ordered at once.

The page's **Mark as ordered**, **Cancel** and **Delete** and the AI tools that do the same go through one service, `PurchaseOrderOrdering`, so an order is never marked ordered without its handlers. An order waiting for approval keeps its supplier, currency, lines and costs as they were sent for approval. When an ordered order's supplier, currency, quantities or unit costs change, the handlers are asked again: when a policy serves the new total, the order goes back to *Waiting for approval* and is ordered once approved; once stock has arrived for it, such a change is refused (cancel the rest and start another order). An e-mailed decision link for the type asks the approver to sign in first. Canceling an order, or deleting a draft, runs every `IPurchaseOrderHandler.ClosedAsync`: the approval handler cancels its pending request, and with Requisitions on the requisition lines on the order are released to be ordered again.

## Purchase requisitions

The **Purchase Requisitions** feature (`CrestApps.OrchardCore.Inventory.Requisitions`, depends on Purchase Orders) adds **Commerce** → **Requisitions**. A `PurchaseRequisition` (`Inventory` collection, concurrency-checked, `PurchaseRequisitionIndex` on number, title, status, demand, account, owner and creation date) asks for stock for a demand:

- `Number` from the `Inventory.PurchaseRequisition` number series (`PR-{seq}` from 1001), `Title`, `Demand` (a `RecordRef` such as `Estimate:…` or `Ticket:…`), `AccountId` (the customer), `Currency`, `LocationId` (received at), `NeededBy`, `Note`, owner and dates.
- `Lines` (`PurchaseRequisitionLine`): stock item, title, SKU, `Quantity`, estimated `UnitCost`, supplier (`SupplierAccountId`, `Supplier`), the purchase order and line it is on, and `FromStock`, `Received` and `Delivered` units.
- `Status`: `Draft`, `Submitted`, `Ordered` (nothing left to order), `Received` (every unit in), `Delivered`, `Canceled`. `PurchaseRequisitionService.StatusOf` works it out from the lines.

`IPurchaseRequisitionService` (Inventory.Core) holds the commands, each under a lock per requisition (`LockAllAsync` in id order for several), re-reading inside it and leaving the commit to the caller:

- `SubmitAsync` sends a draft with lines to purchasing (the page's **Submit to purchasing** saves the lines as posted first, so unsaved quantities are submitted); `CancelAsync` cancels one that isn't delivered (purchase orders made for it are kept).
- `CreatePurchaseOrdersAsync(ids, actor)` groups the units still to order of submitted requisitions by supplier (account, else name), currency and location into new draft purchase orders, each line keeping `RequisitionId` and `RequisitionLineId`. A line already on a purchase order is skipped, so running it twice orders nothing twice; with [supplier price lists](#supplier-price-lists), a line without a supplier is bought from the cheapest supplier, the lines cost the supplier's prices and the order expects its stock after the longest lead time; a line still without a supplier is left with an error.
- `ReleaseAsync(order)` takes the lines on a canceled or deleted purchase order off it, so they are ordered again; the requisition goes back to **Submitted**.
- `ReceivedAsync(order, lines)` records units received for requisition lines. `PurchaseOrderReceiver` calls it through `IPurchaseOrderReceiptHandler`, which can also refuse a receipt before anything is received.

Access follows `IPurchaseRequisitionAccessService` and `PurchaseRequisitionScopeFilter`: **Manage purchase requisitions** (`ManageRequisitions`) sees and changes every requisition; **Request purchases** (`RequestPurchases`) sees one's own and changes one's own drafts. The list, the record source (`PurchaseRequisition` kind), the data sets and the pages use it. Picking stock items needs `ManageInventory` or `RequestPurchases`.

With **Invoicing Estimates** on, `RequisitionEstimateConversionTarget` (name `PurchaseRequisition`) turns a section of an accepted estimate into a submitted requisition: each chosen item line found in stock (by SKU, else by product) becomes a line from the item's preferred supplier (else the supplier with the lowest valid price), at the supplier's price, else the line's unit cost; the estimate is the demand and its bill-to account the customer. A section with nothing counted in stock converts to nothing.

Workflow events: **Purchase Requisition Created**, **Updated**, **Deleted** and **Status Changed** (input `RequisitionId`, `Number`, `Title`, `Status`, `PreviousStatus`, `Demand`, `AccountId`, `Currency`, `Total`, `PurchaseOrderIds`). Tasks: **Submit Purchase Requisition**, **Create Purchase Orders From Requisitions** (no ids: every submitted one) and **Deliver Purchase Requisition**. The `PurchaseRequisitions` recipe step (`Requisitions` list) and deployment step import and export them; the **Purchase requisitions** data set (`RequestPurchases`, scoped, no costs) and **Purchase requisition lines** data set (`ManageRequisitions`, with costs) read them.

### Holds for a demand and delivery

A `StockReservation` can hold units for a demand instead of an order: `Demand` (`Kind:Id`, indexed, `InventoryMigrations` step 4) with an expiry that never comes, so the expired-holds sweep leaves it alone. `IInventoryService.ReserveForDemandAsync`, `ReleaseForDemandAsync` (oldest holds first, partly when asked for fewer units) and `ListForDemandAsync` manage them; `IStockReservationObserver` hears about each. A requisition's holds name the requisition (`PurchaseRequisition:…`):

- `ReserveFromStockAsync` (**Take from stock**) holds what the lines still need from what is available at the requisition's location (`FromStock`); the rest is ordered.
- Units received for a requisition line are held for it as they arrive.
- `CancelAsync` lets every hold of the requisition go.

`IPurchaseRequisitionDelivery.DeliverAsync(requisitionId, serialNumbers, actor)` (**Deliver what's ready**) checks every line with units ready first, then issues each through `IStockIssueService`: the units held for the requisition are let go and consumed with a `Consumed` movement naming the requisition, for its customer. A serialized line delivers the units whose serial numbers are given. The requisition is **Delivered** once every unit is.

`IStockIssueService` (`ValidateAsync`, `IssueAsync`) checks availability (counting the holds of the record served) and every registered `IStockUnitTracker` before it changes anything, then tells the `IStockIssueObserver`s.

## Serial and lot tracking

The **Serial and Lot Tracking** feature (`CrestApps.OrchardCore.Inventory.Tracking`) adds **Commerce** → **Serial numbers**. A product's inventory settings gain a **Purchasing** card: **Track units by** (`InventoryPart.Tracking`: none, `Serial`, `Lot`), the **Usual supplier** (`PreferredSupplierAccountId`, with suppliers as accounts) and, with Assets, **Delivered units become** (`AssetTypeId`); the stock items copy them.

A `TrackedUnit` (`Inventory` collection, concurrency-checked, `TrackedUnitIndex` on stock item, kind, upper-cased number, status, location, purchase order and receipt date) is one serial number or one lot: `Number`, `Quantity` (1 for a serial number), `Issued`, `Status` (`InStock`, `Issued`), `ExpiresOn` for a lot, the purchase order it came on, the `AssetId` it became, a note, its `Issues` (what for and which line, which account or buyer, from where, how many, how many came back, when, by whom) and its `Moves` (transfers between locations and returns to stock). `TrackedUnitIndex` also keeps the record the unit was last issued for (`IssuedForKind`, `IssuedForId`).

`TrackedUnitTracker` is both the `IStockUnitTracker` and an `IPurchaseOrderReceiptHandler`:

- **Receipt.** A serialized line needs one serial number per unit, none repeated or already received; a lot-tracked line needs its lot (and optionally its use-by date). Otherwise the whole receipt is refused and nothing is received. Received units are recorded: one unit per serial number, or units added to the lot at the location.
- **Issue.** A serialized item is issued by serial number: each must have been received, be in stock and be at the location, so a serial number is never issued twice. A lot-tracked item is issued from the lot named, or from the oldest lots first.
- **Transfer.** `IStockTransferService` moves units between locations with their serial numbers: the item page's **Transfer** form (a picker of the serial numbers in stock at the source location), the API (`serialNumbers` on `POST inventory/{stockItemId}/transfer`) and the `transferStock` AI tool go through it. A serialized item needs one serial number per unit, each in stock at the source; the unit's location changes and a `Transferred` move is recorded. Lots don't move on a transfer.
- **Return.** `TrackedUnitTracker.ReturnAsync` puts serial numbers issued for a record back in stock (the ones named, or the last issued), at the location given or where each left, with a `Returned` move.

A serial number is in one place: every issue and transfer checks that each serial number is in stock at the location, and the tracked units are concurrency-checked documents, so two issues or moves of the same serial number racing each other fail when the second is committed. `GET {admin}/api/crestapps/inventory/serial-numbers/search?stockItemId=&locationId=&query=` (route `InventoryConstants.RouteNames.SerialNumberSearch`) answers the serial number pickers: up to 50 in stock, received first first. `ViewInventory` may search; another module adds the permission its pickers need to `SerialNumberSearchOptions.Permissions` (Shipping adds `FulfillOrders`, Work Orders `ManageWorkOrders`).

### Serial numbers of orders

With **Orders**, the count on hand still leaves when an order is paid; the serial numbers move later:

- **Shipped orders** (with **Shipping**). Inventory implements Shipping's `IShipmentSerialNumbers`. The shipment form on the order page offers, for each serialized line, a picker of the serial numbers in stock where the order was sold from (the locations its stock was taken at, else the order's location). A line left empty takes the units received first (first in, first out). Each serial number is checked when the shipment is made and again when it ships: it must be in stock there, chosen once and not in another of the order's shipments still being packed. When the shipment ships, the serial numbers are issued (`StockIssue.StockAlreadyTaken`, so the count isn't taken twice) for the order (`RecordRef("Order", id)`) and its line, to the order's account or, without one, its buyer. A returned shipment puts them back in stock.
- **Orders nobody ships** (Shipping off, or an order paid at a register). The units received first are issued when the order is paid.
- **Cancellations, refunds and returns.** An order canceled or refunded with its stock put back returns every serial number issued for it; an order return puts back, for each line restocked, the units of that line issued last, at the return's location or where they left. A return names how many units came back, not which.

### Serial numbers of work orders

With **Work Orders**, a serialized part recorded as used on a work order leaves its location (such as the van) with its serial numbers: the work order page's **Use** form offers a picker, and a part given none takes the units received first. They are issued for the work order and its line, to its account or customer; the line keeps them (`WorkOrderLine.SerialNumbers`) and each unit's asset joins the work order's assets. The `recordWorkOrderPartUsed` AI tool and the Dispatch field API (`serialNumbers`) take them too. Work orders have no part returns.

The serial number page shows its details, its history and, to those with `ManageInventory`, **Issue** (to a customer). Workflow events: **Serial Number Received**, **Updated** and **Issued**, **Stock Held** and **Stock Hold Released**; task **Issue Stock**. The `TrackedUnits` (`Units` list) and `StockHolds` (`Holds` list, held through the inventory service so only what isn't held yet is held) recipe and deployment steps import and export them; the **Serial numbers and lots** data set reads them, and **Stock reservations** gains `Demand`.

With **Assets** on, `AssetDeliveryObserver` makes each serialized unit issued to a customer (a requisition delivered, an order shipped, a part fitted on a work order) into an asset of the product's asset type: owned by the account (`OwnerKind` `Account`) or, without one, the buyer (`Customer`), the serial number, the product, `Active`, `Deployed`, installed on the day (in the site's time zone), with the external key `Inventory` and the unit's id, so delivering again never makes a second asset. When the unit has no asset yet but exactly one asset of its new owner, or of no customer, already has its serial number (such as one an RMM tool reported), no `Inventory` key and no other product, that asset takes the unit's key instead of a second one being made (another customer's asset with the same serial number is another device and is left alone); the RMM sync does the same the other way round, so a delivered device that later reports through an RMM agent stays one asset. A unit delivered again moves its asset to the new owner, unless the owner was set by hand. The asset is linked to a requisition with the record link kind `ProcuredBy` (inverse `Procured`), and to an order or work order with `DeliveredBy` (inverse `Delivered`). A product without an asset type makes no new asset.

## Audit Trail

With Orchard Core's Audit Trail on, the **Inventory** category records purchase requisitions and purchase orders added, changed and removed, and each change of their status. Purchase Orders and Requisitions each register their part with their feature. Other code can hear about purchase orders through `IPurchaseOrderObserver`.
