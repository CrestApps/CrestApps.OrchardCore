# CrestApps: commerce core

<!-- current-registrations -->

## Current registrations for issue 1412

The original audit below records design decisions at the time. This table lists current visible functions by registering feature, with the common namespace omitted. Agents are listed when their tool set intersects the row. See the [current roster](../../../../src/CrestApps.Docs/docs/ai/agent.md#built-in-agent-roster) and [function reference](../../../../src/CrestApps.Docs/docs/ai/tools.md) for the full lists.

| Feature | Functions | Agents |
| --- | --- | --- |
| Carts.Wishlists | `listMyWishlist`, `updateMyWishlist` | `my-orders-agent` |
| Checkout | `deleteCoupon`, `generateCouponCodes`, `getCoupon`, `getStoreDiscountLink`, `issueCouponCode`, `listCoupons`, `listMyPaymentMethods`, `saveCoupon`, `updateMyPaymentMethod` | `mailing-lists-agent`, `marketing-agent`, `my-account-agent`, `shop-agent` |
| Commerce | `getStoreSetupGuide`, `runStoreSetupStep` | `store-setup-agent` |
| ExchangeRates | `getExchangeRate` | `finance-setup-agent` |
| Fulfillment | `listFulfillmentRequests`, `sendOrderToFulfillmentPartners` | `fulfillment-agent` |
| Inventory | `adjustStock`, `deleteStockLocation`, `exportStockLevels`, `getStockItem`, `importStockCounts`, `listStockItems`, `listStockLocations`, `saveStockLocation`, `setProductStockTracking`, `syncInventory`, `transferStock` | `catalog-agent`, `inventory-agent` |
| Inventory.PurchaseOrders | `cancelPurchaseOrder`, `deletePurchaseOrder`, `getPurchaseOrder`, `listPurchaseOrders`, `markPurchaseOrderOrdered`, `receivePurchaseOrder`, `savePurchaseOrder` | `inventory-agent` |
| Inventory.StockAlerts | `subscribeToStockAlert` | `shop-agent` |
| Orders | `cancelOrder`, `declineMyQuote`, `diagnoseOrder`, `emailStoreOrderLinks`, `findStoreOrder`, `getMyOrder`, `getOrder`, `getSalesSummary`, `listMyOrders`, `listOrders`, `previewRefund`, `refundOrder`, `requestQuote`, `resendOrderConfirmation`, `saveDraftOrder`, `saveStoreEmailTemplate`, `sendCheckoutRecoveryEmail`, `sendOrderInvoice` | `fulfillment-agent`, `my-orders-agent`, `orders-agent`, `payments-agent`, `shop-agent`, `store-setup-agent` |
| Orders.GiftCards | `adjustGiftCardBalance`, `emailGiftCard`, `getGiftCard`, `issueGiftCard`, `listGiftCards`, `updateGiftCard` | `payments-agent` |
| Orders.Returns | `getOrderReturn`, `listOrderReturns`, `receiveOrderReturn`, `requestMyOrderReturn`, `updateOrderReturnStatus`, `withdrawMyOrderReturn` | `my-orders-agent`, `orders-agent` |
| Products | `getProduct`, `listProducts`, `saveProduct`, `saveProductPlans`, `saveProductVariants`, `setProductAddOns`, `setProductPriceTiers`, `setProductStatus`, `updateProductPricing` | `catalog-agent`, `marketplace-agent`, `sales-channels-agent`, `subscriptions-agent` |
| Products.Bundles | `setProductBundleItems` | `catalog-agent` |
| Products.Feeds | `getProductFeedStatus`, `regenerateProductFeedKey`, `setProductFeedDetails` | `sales-channels-agent` |
| Products.Grouped | `setGroupedProducts` | `catalog-agent` |
| Products.Recommendations | `setProductRecommendations` | `catalog-agent` |
| Shipping | `buyShipmentLabel`, `createShipment`, `deleteShipment`, `deleteShippingMethod`, `getMyOrderShipments`, `getOrderFulfillment`, `getShipmentLabelRates`, `saveShippingMethod`, `setProductShippingDetails`, `shipShipment`, `testShippingRates`, `updateShipmentStatus` | `catalog-agent`, `fulfillment-agent`, `my-orders-agent`, `orders-agent`, `store-setup-agent` |
| Taxation | `deleteTaxRule`, `saveTaxRule`, `setProductTaxCategory` | `finance-setup-agent` |
| Taxation.EFiling | `checkEFilingStatus`, `recordEFilingAnswer`, `submitTaxReturnEFiling` | `tax-filing-agent` |
| Taxation.IncomeTax | `deleteIncomeTaxRule`, `saveIncomeTaxRule`, `verifyIncomeTaxRule` | `finance-setup-agent` |
| Taxation.Returns | `amendTaxReturn`, `deleteTaxReturn`, `getTaxReturn`, `listTaxReturnPeriods`, `markTaxReturnFiled`, `prepareTaxReturn`, `recordTaxReturnPayment`, `removeTaxReturnPayment`, `setTaxReturnReady` | `tax-filing-agent` |
| Taxation.Tables | `deleteTaxTable`, `saveTaxTable` | `finance-setup-agent` |
| Taxation.TaxForms | `checkTaxFormFormula` | `finance-setup-agent` |
| Transactions | `addTransactionNote`, `adjustTransaction`, `applyTransactionCredit`, `cancelTransaction`, `cancelTransactionAutoCharge`, `getMyPaymentReceipt`, `getMyStatement`, `getPaymentReceipt`, `getTransaction`, `listPaymentIssues`, `listPayments`, `listRefunds`, `listTransactions`, `payMyTransaction`, `previewTransactionAction`, `recordTransactionPayment`, `refundPayment`, `resolvePaymentIssue`, `resolveRefund`, `reverseTransactionEntry`, `sendTransactionNotice`, `setPartyCollectionSettings`, `setTransactionRemindersPaused` | `my-billing-agent`, `payments-agent`, `transactions-agent` |

<!-- end current-registrations -->

Part of the [AI tool coverage plan](README.md). Status: built in pull request #1334, as recorded in [status.md](status.md), which also says where a tool is narrower than this file. What is left is in [issue #1412](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1412), parts M1, M3, M5 to M9, F9 and F10. The design rules, the permission and approval model and the test plan that apply to every tool below are in [01-foundation.md](01-foundation.md) and [03-testing.md](03-testing.md); the final agent roster is in [02-agents.md](02-agents.md) and wins over the agent notes in this file.

Scope: the 21 back-office commerce modules under `src/Modules/` — Products (+ Products.AzureAI, Products.Elasticsearch, Products.Lucene), Inventory, Carts, Checkout, Orders, Commerce, Commerce.StoreProfile, Commerce.Webhooks, Markets, Taxation, Shipping, Fulfillment, Fulfillment.Printify, Stripe, PayLater, Transactions, Receipts, PointOfSale — with their shared code in `src/Core/*` and `src/Abstractions/*`. Everything below was read from code (manifests, admin menus, controllers, settings drivers, permission classes, recipe steps, core services); the user manual under `src/CrestApps.Docs/docs/user-manual/commerce/` was used only to cross-check. The two plans (`docs/ecommerce-plan.md`, `docs/commerce-suite-review-and-plan.md`) say nothing about admin AI tools.

Findings that apply to the whole group:

- **No AI tools exist in any of these modules today.** `AddCoreAITool` is not called in any of them. The five customer-facing shopping tools in `CrestApps.OrchardCore.AgenticCommerce` (`searchStoreProducts`, `getStoreProduct`, `startStoreCheckout`, `addToStoreCart`, `getStoreCart`) are a different audience and are left alone; every tool below is a merchant tool and is new.
- **What is a content item and what is its own store.** Content items (reachable through the generic content tools): products and product listing pages (any content type carrying `ProductPart` / `ProductListingPart`, with `ProductPricePart`, `ProductVariantsPart`, `ProductBundlePart`, `ProductGroupPart`, `ProductRecommendationsPart`, `ProductFeedPart`, `InventoryPart`, `ShippingPart`, `TaxationPart`, `ProductMarketsPart`, `GiftCardPart`). Own stores (not reachable through content tools): orders (`IOrderStore`), order returns (`IOrderReturnStore`), gift cards (`IGiftCardStore`), coupons and generated codes (`ICouponStore`), stock items / movements / reservations / locations (`IStockItemStore`, `IStockMovementStore`, `ICatalog<StockLocation>`), purchase orders (`IPurchaseOrderStore`), shipments (`IShipmentStore`), shipping zones with their methods (`INamedCatalog<ShippingZone>`), currencies (`INamedCatalog<CurrencyEntry>`), markets (`IMarketStore`), tax categories / types / jurisdictions / rules / tables (named catalogs), transactions (`ITransactionManager`), payment attempts, refunds and payment issues (`IPaymentAttemptStore`, `IPaymentRefundStore`, `IPaymentIssueStore`), registers, POS departments and shifts (Point of Sale stores).
- **The generic content write tool bypasses the product editor's rules.** `createOrUpdateContentItem` writes the JSON and calls `IContentManager.ValidateAsync`; it does not run display drivers. The product rules live only in drivers: `ProductPartDisplayDriver.UpdateAsync` (price not negative, sale price below price, sale ends after it starts, the currency must exist, site-time to UTC conversion) and `ProductVariantsPartDisplayDriver.UpdateAsync` (variants generated by `ProductVariants.Combine`, duplicate variant SKU check). Content handlers still run (stock items sync, search records refresh). This is why two narrow product write tools are proposed.
- **Money.** Refund is the only money-moving action the admin UI has (no capture, void, payout or admin "charge": payments are captured at checkout; `ITransactionCommandService.ChargeSavedPaymentMethodAsync` exists but its own remarks say only server code may call it and no admin action calls it, so no tool is proposed for it). Refunds run through `ICheckoutRefundService.RequestRefundAsync` (`DefaultCheckoutRefundService` in Checkout.Core), which calls the payment provider's `ICheckoutPaymentRefundProvider` (Stripe: `StripeCheckoutPaymentProvider`); a provider that cannot refund records the refund as `PendingManualReview`. Other actions that cost or create money and are marked `External`: buying a carrier label (`ICarrierProvider.BuyLabelAsync`, EasyPost), issuing a gift card or changing its balance (stored value).
- **Where the tools live and how they are gated.** Each tool belongs in its own module's `AIToolsStartup` gated by `[RequireFeatures("CrestApps.OrchardCore.AI")]` and additionally by the feature that owns the screen (for example Returns tools by `CrestApps.OrchardCore.Orders.Returns`). This also matters technically: several services the tools need are module classes, not Core contracts (`DraftOrderService`, `OrderReturnService`, `GiftCardEmailSender`, `CouponEditor`, `InventorySyncService`, `CurrencyUsageService`, `IMarketStore`, `IStripeConnectService`, `PosShiftService`, the POS stores).
- **Logic that today exists only inside controllers or settings drivers** and must be extracted before a tool can reuse it is called out per module (purchase orders, markets, registers, departments, stock locations, product feed key, store setup progress, manual refund settlement, the commit-and-retry handling of stock changes).
- **Dates.** The repository rule is never to show UTC: every tool takes and returns dates in the site or user time zone through `ILocalClock`, as the controllers do.

## Commerce — `CrestApps.OrchardCore.Commerce`

**What an admin can do in the UI:**

- Commerce → Set up your store (`StoreSetupController.Index`, permission `SetUpStore`): see the ordered steps contributed by every enabled module's `IStoreSetupStep`, which are done, skipped or optional, what is set up now, and a link to the page that does each in full.
- Run a step's quick action (`Run`, POST) with the step's own fields. Quick actions verified in code: add the Product content type (Products), choose the store currency (Checkout `CurrencySetupStep`, field `currency`), store name / email / phone / address (Receipts `StoreDetailsSetupStep`), a flat shipping amount per order (Shipping `ShippingSetupStep`), bank-transfer instructions (Pay Later `OfflinePaymentsSetupStep`), add the staff roles Store manager, Warehouse, Customer support and Marketing (Commerce `StaffRolesSetupStep`, step name `staff-roles`). The Stripe, tax and test-order steps have no quick action, only a link.
- Skip a step, or undo the skip (`Skip`, POST).
- Registers the shared Commerce admin menu. The shopper account overview (`AccountController`) is storefront only.

**Already covered:** nothing.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `getStoreSetupGuide` | Read | no | `SetUpStore` | Lists the "Set up your store" steps in order with whether each is done, skipped or optional, what is set up now, the admin page that does it in full, and the fields its quick action takes. Use it when asked what is left before the store can sell, and before running a step. | StoreSetupAgent |
| `runStoreSetupStep` | Security | yes | `SetUpStore` | Runs one setup step's quick action with the given field values (for example add the Product type, choose the store currency, save the store details, add a flat shipping rate, add the staff roles) and marks the step done. Only steps that report a quick action can be run; some of them create a content type or roles. | StoreSetupAgent |
| `skipStoreSetupStep` | Write | no | `SetUpStore` | Marks a setup step as skipped, or clears the skip, so the guide moves on. It changes only the guide's progress. | StoreSetupAgent |

**Implementation notes:** Resolve `IEnumerable<IStoreSetupStep>` (contract in `src/Abstractions/CrestApps.OrchardCore.Abstractions/Commerce/StoreSetup.cs`), order by `Order` then `Name`, call `DescribeAsync` (title, description, `IsDone`, `Status`, `IsOptional`, `Url`, `Fields` with name / label / value / type / hint / required / options, `ActionText`) and `RunAsync(new StoreSetupActionContext { Values })`. Progress is `StoreSetupSettings` (`Completed`, `Skipped`) in site settings. The bookkeeping (`UpdateProgressAsync`, the "current step" rule, the `setup.` form-field prefix) is private to `StoreSetupController` and must move to a small service first. `runStoreSetupStep` is `Security` because the `staff-roles` step creates roles that receive permissions through stereotypes and the Products step creates a content type; `SetUpStore` is declared `isSecurityCritical`.

**Test prompts:**

- "What's left to set up before my store can take its first order?"
- "Set the store currency to EUR and add a flat shipping rate of 5 per order."
- "Add the staff roles for the store."
- "Skip the tax step for now."

## Products — `CrestApps.OrchardCore.Products`, `CrestApps.OrchardCore.Products.Listing`, `CrestApps.OrchardCore.Products.Comparison`, `CrestApps.OrchardCore.Products.Bundles`, `CrestApps.OrchardCore.Products.Grouped`, `CrestApps.OrchardCore.Products.Recommendations`, `CrestApps.OrchardCore.Products.Feeds`, `CrestApps.OrchardCore.Products.Api`

**What an admin can do in the UI:**

- Commerce → Products (`ProductsAdminMenu`: the Contents list filtered to every type that has `ProductPart`, permission `ListContent`) → create, edit, publish, clone, delete product content items. The editor carries: `ProductPart` (price, currency, SKU, compare-at price, sale price with start and end, min / max / step quantity, volume tiers, role discounts, add-ons, external URL and button text, purchasable, featured, position, price display), `ProductPricePart` (several named prices, one-time or recurring with interval, trial, setup fee, custom amount), `ProductVariantsPart` (options such as Size and Color, and the variants generated from them, each with SKU, price, compare-at, sale price, image, enabled), `ProductBundlePart` (up to 10 parts with quantities), `ProductGroupPart` (up to 20 products), `ProductRecommendationsPart` (upsells and cross-sells), `ProductFeedPart` (brand, GTIN, MPN, condition, Google category, exclude from feeds, agent visibility).
- Commerce → Product Listings (Contents list of types with `ProductListingPart`): listing pages with their filters, sorting, layout and paging.
- Commerce → Currencies (`CurrenciesController`, `ManageCurrencies`): list and search, create, edit, delete. Delete is refused while products are priced in the currency (`CurrencyUsageService.GetProductsUsingAsync`).
- Settings → Commerce → Product feeds (`ProductFeedSettingsDisplayDriver`, `ManageProductFeeds`): default brand / condition / Google category, include out-of-stock, agent defaults, the feed URLs (`/feeds/products.xml`, `/feeds/products.csv`), make a new access key or remove it, and the list of what Merchant Center would refuse.
- Content type editor: Product part options, variant option settings (filterable), product page layout, and per-field product attribute settings (`ProductPartSettingsDisplayDriver`, `ProductVariantsPartSettingsDisplayDriver`, `ProductPageSettingsDisplayDriver`, `ProductAttributeSettingsDisplayDriver`).
- Import and export products as CSV through Content Transfer handlers (`ContentTransfer/*`, another group's module).
- Storefront only: listing pages, compare (`products/compare`), cards, the feed URLs, the Catalog API (`CatalogApiEndpoints`).

**Already covered:** content tools cover creating, reading, editing, cloning, publishing and deleting products, bundles, grouped products, recommendations, feed fields and listing pages — but see the validation gap above, and `searchForContentItems` takes only a text term (no content type, SKU, price or stock filter). `applyContentTypeDefinitionFromRecipe` covers the part and field settings. Recipe step `Currencies` (through `importOrchardCoreRecipe`) creates or updates currencies. `ProductFeedSettings` goes through the generic settings tools. Background tasks "Product Sales" and "Product Search Indexing" need no tool.

**Settings groups:** `ProductFeedSettings` / group `product-feeds` / permission `ManageProductFeeds` / secrets: `Key` (the feed access key; it is generated, never typed — the form posts `KeyAction` = `new` or `remove`, so exclude it from `updateSiteSettings` and use `regenerateProductFeedKey`).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listProducts` | Read | no | `ListContent` (and `ViewContent` on each item) | Lists products (content items whose type has the Product part) with content item id, type, SKU, price and currency, sale price and dates, variant count, published state and, when Inventory is on, units available. Filters by text, exact SKU of a product or variant, content type, on sale, and published or draft, with paging; use it to find a product before editing it, its price or its stock. | CatalogAgent |
| `saveProductVariants` | Write | no | `EditContent` (and `PublishContent` when asked to publish) | Sets a product's options (for example Size and Color) and its variants' SKU, price, compare-at price, sale price, image and enabled flag. Variants are generated from the options and existing variant ids are kept, so stock and past orders keep pointing at them; it refuses a SKU used by two variants and saves a draft unless told to publish. | CatalogAgent |
| `updateProductPricing` | Write | no | `EditContent` (and `PublishContent` when asked to publish) | Changes the price fields of one product, or of one of its variants: price, compare-at price, sale price and the sale's start and end in the site's time zone, with the same checks as the product editor. Use it for price changes and scheduled sales; use the content tools for everything else on a product. | CatalogAgent |
| `listCurrencies` | Read | no | `ManageCurrencies` | Lists the currencies the store can price products in, with ISO code and display name, optionally filtered by text. | CatalogAgent |
| `saveCurrency` | Write | no | `ManageCurrencies` | Adds a currency by three-letter ISO 4217 code and display name, or renames an existing one. | CatalogAgent |
| `deleteCurrency` | Destructive | yes | `ManageCurrencies` | Deletes a currency. It is refused while any product is priced in it; the products are named so their prices can be changed first. | CatalogAgent |
| `getProductFeedStatus` | Read | no | `ManageProductFeeds` | Returns the product feed's XML and CSV addresses, whether an access key and the site base URL are set, how many items the feed holds, and the problems found (which product, what Merchant Center would refuse, whether it was left out). Use it to check a feed before submitting it to Google, Meta or TikTok. | CatalogAgent |
| `regenerateProductFeedKey` | Security | yes | `ManageProductFeeds` | Makes a new access key for the product feed addresses, or removes the key so the feed is public. A new key stops every feed address already given to a shopping channel from working until it is updated there. | CatalogAgent |

**Implementation notes:**

- `listProducts`: product types come from `ProductContentTypes.GetProductTypesAsync` (module class). SKU lookup through `ProductSkuIndex` (`ContentItemId`, `ContentType`, `Sku`, `VariantId`, `Published`, `Latest`); authorize each item with `ViewContent` as `CatalogApiEndpoints` does. Stock is optional: resolve `IStockItemStore` and call `ListByProductAsync` only when Inventory is enabled (the Products module must not reference Inventory types beyond its `.Core`).
- `saveProductVariants`: reuse `ProductVariants.Combine(options, existing, newId)` and the duplicate-SKU and non-negative price checks, which today exist only in `ProductVariantsPartDisplayDriver.UpdateAsync` — extract them to `Products.Core`. Save through `IContentManager` so `InventoryContentHandler` and `ProductSearchContentHandler` run.
- `updateProductPricing`: the rules are only in `ProductPartDisplayDriver.UpdateAsync` (and `ProductPriceEditor` in Core for the multi-price part) — extract a shared validator; better still, move the rules into a content handler's validation so `createOrUpdateContentItem` is protected too. Currency must exist (`IProductCurrencyProvider.FindByCodeAsync`). It is deliberately limited to price fields; multi-price (`ProductPricePart`) editing stays with the content tools.
- Currencies: `INamedCatalogManager<CurrencyEntry>` (`Name` is the ISO code). Validation is in `CurrencyEntryHandler.ValidatingAsync`, so it applies to any caller; the delete guard `CurrencyUsageService` is only called by the controller and must be called by the tool.
- Feed: `IProductFeedService.GetAsync(currency: null, fresh: true)` returns `ProductFeed(Items, Problems)`. The key is written inline in the settings driver (`Convert.ToHexString(RandomNumberGenerator.GetBytes(16))`); extract it. Return the addresses with the key masked.
- `IProductSearchIndexRefresher.RequestRebuildAsync()` exists but no admin action calls it, so no tool is proposed.

**Test prompts:**

- "Which products are on sale right now, and until when?"
- "Find the product with SKU MUG-BLUE and tell me its price and stock."
- "Put the Classic Mug on sale at 9.99 from Friday to Sunday."
- "Add a Size option with S, M and L to the T-shirt and give each variant its own SKU."
- "Is my Google product feed healthy? What would Merchant Center reject?"

## Inventory — `CrestApps.OrchardCore.Inventory`, `CrestApps.OrchardCore.Inventory.StockAlerts`, `CrestApps.OrchardCore.Inventory.Api`

**What an admin can do in the UI:**

- Commerce → Inventory (`InventoryAdminController.Index`, `ViewInventory`): list and search stock items, filter All / Low stock / Out of stock / Backordered.
- "Sync" (`Sync`, POST, `ManageInventory`): start counting products whose type gained the Inventory part and refresh titles, SKUs and thresholds.
- Export every counted product and variant as CSV (`Export`, `ViewInventory`); import counts from CSV, all or nothing, at most 10,000 rows and 2 MB (`Import`, `ManageInventory`).
- A stock item's page (`Item`, `ViewInventory`): levels at each location, units held for orders, movement history, how many shoppers wait for a back-in-stock email.
- On that page (`ManageInventory`): Receive or Adjust (`Adjust`), Count (`Count`), Transfer between locations (`Transfer`), Recount from the history (`Rebuild`).
- Settings → Commerce → Inventory (`InventorySettingsDisplayDriver`, `ManageInventory`): default low-stock threshold, hold minutes, roles notified of low stock, and the list of stock locations (add, rename, reorder, remove; the default location cannot be removed).
- On each product: the Inventory part (`TrackInventory`, `AllowBackorder`, `LowStockThreshold`, `ReleaseDateUtc`).
- Workflow event "Low stock" (`LowStockEvent`); low-stock notifications to the configured roles; background task "Expired stock holds".
- Storefront only: back-in-stock subscribe (`StockAlertsController`), availability API.

**Already covered:** content tools cover the Inventory part on a product. Recipe steps `Stock` (set counts by SKU or content item id) and `StockLocations` (add or update locations) through `importOrchardCoreRecipe`. `InventorySettings` through the generic settings tools, except the locations (see below). The workflow tools cover the Low stock event. Reports "Stock on hand" and "Stock movements" are registered with the Reports module (`AddReport<StockOnHandReport>`, `AddReport<StockMovementsReport>`) and belong to whatever generic report tool that group proposes.

**Settings groups:** `InventorySettings` / group `inventory` / permission `ManageInventory` / secrets: none. Two cautions for the generic settings tools: the same page edits the stock locations, which are saved to `ICatalog<StockLocation>` and not to the settings object (`settings.Locations` is emptied on every save), so `Locations` must not be offered as a settings field; and changing `DefaultLowStockThreshold` queues `InventorySyncService.SyncAllAsync` as deferred work.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listStockItems` | Read | no | `ViewInventory` | Lists the products and variants the store counts, with SKU, units on hand, held and available, the low-stock threshold and whether backorders are allowed. Filters by text (SKU or title) and by all, low, out of stock or backordered, with paging; use it to answer stock questions and to get a stock item id. | InventoryAgent |
| `getStockItem` | Read | no | `ViewInventory` | Returns one stock item, found by id, by SKU, or by product and variant, with its level at each location, the units held for unpaid orders, how many shoppers wait for a back-in-stock email, and a page of its movement history. Use it before changing stock. | InventoryAgent |
| `adjustStock` | Write | no | `ManageInventory` | Changes a stock item's units at one location: `receive` adds units that arrived, `adjust` corrects up or down, `count` sets the units on hand to what was counted. Each change is recorded as a movement with its reason; if someone else changed the same item at the same moment it reports busy and nothing is saved. | InventoryAgent |
| `transferStock` | Write | no | `ManageInventory` | Moves units of a stock item from one location to another without changing the total on hand. Only units that are available (not held for orders) can move, and the destination must be a listed location. | InventoryAgent |
| `importStockCounts` | Write | no | `ManageInventory` | Sets the units on hand of many items at once from rows of SKU (or content item id and variant id) and counted units. It is all or nothing: if any row is wrong nothing changes and the problems come back by row; at most 10,000 rows. | InventoryAgent |
| `rebuildStockItem` | Write | no | `ManageInventory` | Recomputes one stock item's units on hand from its movement history. Use it only when the stored count is in doubt. | InventoryAgent |
| `syncInventory` | Write | no | `ManageInventory` | Starts counting products whose type gained the Inventory part and refreshes every stock item's title, SKU and threshold from its product; returns how many products were checked. Use it after adding the Inventory part to a type or when stock items look stale. | InventoryAgent |
| `listStockLocations` | Read | no | `ViewInventory` | Lists the store's stock locations in the order orders take units from them, with id, name and address. Use it to get a location id for stock changes, purchase orders, returns and registers. | InventoryAgent |
| `saveStockLocation` | Write | no | `ManageInventory` | Adds a stock location or changes its name, address or place in the order orders take units from. A location keeps its id because stock levels and movements point at it. | InventoryAgent |
| `deleteStockLocation` | Destructive | yes | `ManageInventory` | Removes a stock location from the list. The default location cannot be removed; units still at a removed location stay on their items and can be sold or transferred out. | InventoryAgent |

**Implementation notes:**

- Reads: `IStockItemStore.PageAsync(new StockItemQuery { Search, Filter }, skip, take)`, `FindByIdAsync`, `FindBySkuAsync`, `FindAsync(contentItemId, variantId)`; `IStockMovementStore.PageAsync(stockItemId, …)`; holds are queried by the controller straight from `ISession` on `StockReservationIndex` (collection `InventoryConstants.CollectionName`) — move that query into a store method; waiting alerts from `StockAlertService.CountWaitingAsync` (only when the StockAlerts feature is on).
- Writes: `IInventoryService.AdjustAsync(stockItemId, locationId, StockMovementKind.Received or Adjusted, quantity, reason, StockActor.ForUser(user))`, `SetCountAsync`, `TransferAsync`, `RebuildAsync`; `InventorySyncService.SyncAllAsync`; `StockCountImporter.ImportAsync(rows, reason, actor)`. `IInventoryService` works in the caller's unit of work: the controller commits with `ISession.SaveChangesAsync`, turns `ConcurrencyException` into "busy, try again" and cancels the session on import problems (`CommitAsync`, private). Each write tool must do the same; put that wrapper in one shared helper rather than copying it.
- Locations: `IInventoryLocationService.GetLocationsAsync()` for reads. The add / rename / reorder / remove logic (`ParseLocations`, `SaveLocationsAsync`, maximum count, default-location guard, ignoring locations owned by other records such as a technician's van, `OwnerKind` not null) lives only in `InventorySettingsDisplayDriver` — extract it to a location management service the tool, the driver and the `StockLocations` recipe step share.
- `importStockCounts` rewrites many counts in one call. It is `Write` by the rules (each change is a movement and can be corrected by another count), but it is the one inventory tool where approval may still be wanted; see Open questions.
- The Inventory API feature already exposes list / get / receive / adjust / count / transfer with the same permissions (`InventoryAdminApiEndpoints`); its mapper `StockItemApiMapper` is a ready model for the tool output.

**Test prompts:**

- "What's low on stock?"
- "How many blue mugs do we have, and where?"
- "We received 40 units of SKU MUG-BLUE at the main warehouse."
- "I counted 12 of the large T-shirt in the shop; set it to that."
- "Move 5 of SKU CANDLE-01 from the warehouse to the downtown shop."

## Purchase Orders — `CrestApps.OrchardCore.Inventory.PurchaseOrders`

**What an admin can do in the UI:**

- Commerce → Purchase orders (`PurchaseOrdersAdminController.Index`, `ViewInventory`): list, search and filter by status (Draft, Ordered, Partially received, Received, Canceled).
- Create (`ManageInventory`): supplier, supplier email, location the stock arrives at, currency, expected date, note, and optionally start with the items that are low on stock.
- Open a purchase order (`ViewInventory`) and edit it (`ManageInventory`): details and lines (stock item, quantity ordered, unit cost). Received or canceled orders cannot be changed.
- Mark ordered (`MarkOrdered`), Receive some lines or all that is outstanding (`Receive`, records `Received` movements at the order's location), Cancel (what was already received stays in stock), Delete (drafts only).

**Already covered:** nothing (no recipe step for purchase orders). Report data sets for Report Builder exist (`PurchaseOrdersReportDataSet`, `PurchaseOrderLinesReportDataSet`).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listPurchaseOrders` | Read | no | `ViewInventory` | Lists purchase orders with number, supplier, status, location, expected date, units ordered and received, and total; filters by text and status, with paging. | InventoryAgent |
| `getPurchaseOrder` | Read | no | `ViewInventory` | Returns one purchase order with its details and lines (stock item, SKU, ordered, received, outstanding, unit cost). Use it before changing or receiving it. | InventoryAgent |
| `savePurchaseOrder` | Write | no | `ManageInventory` | Creates a draft purchase order (supplier, location, expected date, note, lines, or started from the items that are low on stock) or changes one that is not yet received or canceled. It does not send anything to the supplier. | InventoryAgent |
| `markPurchaseOrderOrdered` | Write | no | `ManageInventory` | Marks a draft purchase order with at least one line as ordered, so its items can be received when they arrive. | InventoryAgent |
| `receivePurchaseOrder` | Write | no | `ManageInventory` | Records items of an ordered purchase order as arrived, by line and quantity or everything still outstanding, adding them to stock at the order's location. The order becomes received once nothing is outstanding. | InventoryAgent |
| `cancelPurchaseOrder` | Destructive | yes | `ManageInventory` | Cancels a purchase order that is not fully received. What already arrived stays in stock; a canceled order cannot be changed or reopened. | InventoryAgent |
| `deletePurchaseOrder` | Destructive | yes | `ManageInventory` | Deletes a draft purchase order. An order already sent to a supplier cannot be deleted, only canceled. | InventoryAgent |

**Implementation notes:** `IPurchaseOrderStore` (`PageAsync(PurchaseOrderQuery { Search, Status, All })`, `FindByIdAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, `ListSuppliersAsync`) and `PurchaseOrderReceiver.ReceiveAsync(order, quantitiesByLineId, actor)` are in `Inventory.Core`. Everything else is private to `PurchaseOrdersAdminController`: number generation (`NewNumberAsync`), the low-stock starter lines (`LowStockLinesAsync`), `ApplyDetailsAsync`, `ApplyLinesAsync`, the status guards, and the commit with `ConcurrencyException` handling after receiving. Extract a `PurchaseOrderService` first; without it the tools would duplicate about 200 lines of controller logic.

**Test prompts:**

- "Start a purchase order with Acme Supplies for everything that's low on stock."
- "Which purchase orders are still waiting to arrive?"
- "The Acme order came in complete; receive it all."
- "Cancel purchase order PO-2026-0012."

## Checkout — `CrestApps.OrchardCore.Checkout`, `CrestApps.OrchardCore.Checkout.TestProvider`, `CrestApps.OrchardCore.Checkout.Api`

**What an admin can do in the UI:**

- Commerce → Coupons (`CouponsAdminController`, `ManageCoupons`): list, search (code or description) and filter Active / Not available / Disabled; create and edit a coupon or an automatic discount (code, method, kind percentage or fixed amount with currency, target, enabled, start and end, total and per-customer use limits, minimum and maximum spend, minimum quantity, buy X get Y, how often per order, what it combines with, limits to products and categories (added by the Orders module's `CouponItemLimitsDisplayDriver`), limits to one customer or email, to transaction sources and to checkout kinds); delete (also deletes its generated codes); generate 1 to 5,000 unique codes with an optional prefix and uses per code; download the generated codes with their use counts as CSV; see recent uses, held uses and the discount link (`/discount/{code}`).
- Settings → Commerce → Checkout (`CheckoutSettingsDisplayDriver`, `ManageCheckoutSettings`): the checkout layout.
- Storefront only: the checkout pages, payment endpoints, discount links, the Checkout API. The Test payments feature is switched by configuration and environment.

**Already covered:** recipe step `Coupons` (through `importOrchardCoreRecipe`) creates or updates coupons by code with the editor's rules; it never changes use counts. `CheckoutSettings` goes through the generic settings tools. Background task "Checkout Payment Reconciliation" needs no tool. The headless Coupon API (`CouponAdminApiEndpoints`: list, get, create, update, delete with `ManageCoupons`) already does what the tools need without the display manager.

**Settings groups:** `CheckoutSettings` / group `checkout` / permission `ManageCheckoutSettings` / secrets: none. Only `Layout` is edited on this page; `Currency` is set by the setup guide's currency step (`CurrencySetupStep`), and no editor was found in this group for `DefaultPaymentMethod` or `SessionLifetimeHours` (unverified whether another module edits them).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listCoupons` | Read | no | `ManageCoupons` | Lists coupons and automatic discounts with code, description, what they take off, dates, use limit and uses so far, and whether each can be used now. Filters by text and by active, not available or disabled, with paging; it also flags enabled coupons that have neither a use limit nor an end date. | PromotionsAgent |
| `getCoupon` | Read | no | `ManageCoupons` | Returns one coupon by id or code with all its rules, its recent uses with what each paid for, uses currently held by open checkouts, the count of generated codes and how many were used, and its discount link. Optionally lists the generated codes with their use counts. | PromotionsAgent |
| `saveCoupon` | Write | no | `ManageCoupons` | Creates or changes a coupon or automatic discount: code, percentage or fixed amount, what it applies to, dates in the site's time zone, use limits, spend and quantity conditions, buy X get Y, product, category, customer and channel limits, and what it combines with. It is checked with the same rules as the coupon editor and never changes how often a coupon was used. | PromotionsAgent |
| `deleteCoupon` | Destructive | yes | `ManageCoupons` | Deletes a coupon together with all its generated codes. Orders that already used it keep their discount. | PromotionsAgent |
| `generateCouponCodes` | Write | no | `ManageCoupons` | Generates 1 to 5,000 unique codes that share a coupon's discount and rules, with an optional prefix and a use limit per code, and returns them. Not available for an automatic discount. | PromotionsAgent |

**Implementation notes:** `ICouponStore` (`GetAllAsync`, `FindByIdAsync`, `GetByCodeAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, `DeleteGeneratedCodesAsync`, `GenerateCodesAsync(coupon, count, prefix, usesPerCode)`, `ListGeneratedCodesAsync`, `CountGeneratedCodesAsync`), `ICouponRedemptionService.ListAsync(code, take)` and `CountHeldAsync(code)`, `ICheckoutReferenceDescriber` to name what a use paid for. Validation and mapping are in `CouponEditor.ValidateAsync(model, existingItemId, modelState)` and `CouponEditor.Apply(model, coupon)` (module class working on `CouponEditViewModel`); follow `CouponAdminApiEndpoints.CreateAsync` / `UpdateAsync` (`ToModel`, `ValidateKind`, `ApplyLimits`), which already bypass the display manager and include the product and category limits. The generate-codes argument checks (count range `CheckoutConstants.MaxGeneratedCodes`, prefix up to 12 letters, digits or dashes, uses per code above zero) are in the controller and must be repeated. Generated codes are bearer discounts: return them only from `generateCouponCodes` and `getCoupon` when asked.

**Test prompts:**

- "Create a 15% off coupon SPRING15 valid through the end of April, one use per customer."
- "Which coupons are active, and how many times has each been used?"
- "Generate 200 single-use codes for the WELCOME10 coupon with the prefix VIP."
- "Disable the BLACKFRIDAY coupon."

## Orders — `CrestApps.OrchardCore.Orders`, `CrestApps.OrchardCore.Orders.Api`

**What an admin can do in the UI:**

- Commerce → Orders (`OrdersAdminController.Index`, `ManageOrders`): list, search (order number or customer email) and filter by status (Placed, Paid, Awaiting payment, Canceled, Drafts, Any) and channel (Online, Point of sale, Drafts sent by staff, AI agents); export the filtered list as CSV with one row per line (`Export`).
- Commerce → My Orders (`Mine`, `ViewOwnOrders`): the signed-in person's own orders.
- An order's page (`Detail`): lines, totals, tax, discounts, tenders, payment risk and disputes (read only), what can still be refunded and what is still owed, the pay link of an order the store created, and sections other modules add (shipments, returns, offline payment).
- On that page (`ManageOrders`): add a note (`AddNote`); refund an amount or everything refundable, with a reason, optionally restocking and optionally as store credit (`Refund`); cancel with a note, optionally refunding and restocking (`Cancel`); send the confirmation again (`ResendConfirmation`); print the invoice (`Invoice`) or a packing slip for the order or one shipment (`PackingSlip`).
- Create an order for a buyer (`DraftOrdersAdminController.Create` / `Edit`): buyer email and name, products with variant, quantity and an optional quoted price each, a note, a pay-by date; "Update prices" re-prices without saving; "Save draft" saves and holds stock; "Add items" starts a new draft tied to a paid order. Send the invoice or the quote by email (`SendInvoice`); a quote request from a buyer is a draft order answered the same way.
- Settings → Commerce → Orders (`OrderSettingsDisplayDriver`): send confirmations, recovery emails and their delay, take quote requests, the order bump product / percentage / headline. Settings → Commerce → Emails (`OrderEmailTemplateSettingsDisplayDriver`): the email layout and a template (enabled, subject, body) per email kind.
- Dashboard widget "Sales summary"; workflow events Order paid / canceled / refunded; thirteen reports registered with the Reports module (sales, category sales, customers, cohorts, checkout conversion, product sales, country sales, tax, VAT OSS, discounts, refunds, disputes, unfulfilled orders), each requiring `ManageOrders`.
- Storefront only: cart checkout, the buyer's order pages, guest order links, find and track my order, pay links, quote request and decline, account creation from a confirmation.

**Already covered:** nothing for orders (they are not content items and have no recipe step). `OrderSettings` and `OrderEmailTemplateSettings` go through the generic settings tools. The workflow tools cover the order events. The order reports belong to the Reports group's generic report tool, if one is proposed (a `listReports` / `runReport` pair would cover all thirteen); no per-report tool is proposed here.

**Settings groups:** `OrderSettings` / group `orders` / permission `ManageOrders` / secrets: none. `OrderEmailTemplateSettings` / group `order-emails` / permission `ManageOrders` / secrets: none (Liquid subject and body per email kind).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listOrders` | Read | no | `ManageOrders` | Lists orders with number, date, customer, status, channel, fulfilment status, total, refunded amount and whether money is still owed. Filters by order number or customer email, status (placed, paid, awaiting payment, canceled, drafts, any), channel, customer, and placed-between dates, with paging; it also returns the link that exports the same list as CSV. | OrdersAgent |
| `getOrder` | Read | no | `ManageOrders` | Returns one order by id or order number: customer and addresses, lines, discounts, tax, totals, how it was paid, notes, refunds, disputes, payment risk, what can still be refunded and what is still owed, plus links to its admin page, invoice, packing slip and, for an order the store created, its pay link. Use it before refunding, canceling, shipping or answering a customer. | OrdersAgent |
| `addTimelineNote` | Write | no | `ManageOrders` | Adds an internal note to an order's timeline (`recordKind` `Order`) under the current user's name, as the order page's Notes card does. The buyer does not see it. A Timeline module tool that works on any record with a timeline. | OrdersAgent |
| `refundOrder` | External | yes | `ManageOrders` | Gives money back for an order: an amount, or everything still refundable, newest payment first through the payment provider, optionally putting the items back into stock or giving the amount as store credit instead. A refund cannot be undone; a payment method that cannot refund automatically is recorded for settling by hand. | OrdersAgent |
| `cancelOrder` | Destructive | yes | `ManageOrders` | Cancels an order with an optional note, optionally refunding everything paid and putting what it sold back into stock; anything still owed for it is canceled too. A canceled order cannot be reopened, and if the refund fails the order is left as it was. | OrdersAgent |
| `resendOrderConfirmation` | External | yes | `ManageOrders` | Emails a paid order's confirmation to the customer again and notes it on the order. It needs the order to have a customer email and the site's email to be set up. | OrdersAgent |
| `saveDraftOrder` | Write | no | `ManageOrders` | Creates or changes an order the store puts together for a buyer, or answers a quote request: buyer email and name, products with variant, quantity and an optional quoted price, a note and a pay-by date. It returns the priced lines and any stock problems, holds the items from stock when saved, can price without saving, and can start a new draft that adds items to a paid order. | OrdersAgent |
| `sendOrderInvoice` | External | yes | `ManageOrders` | Emails the buyer the invoice of a draft order, or the quote, with the link to review and pay it; sending again is allowed while it is unpaid. It needs the site's email and base URL to be set up. | OrdersAgent |

**Implementation notes:**

- Reads: `IOrderStore.PageAsync(OrderQuery, skip, take)` (`Statuses`, `Search`, `Channel`, `CustomerId`, `CustomerEmail`, `CreatedOnOrAfter`, `CreatedBefore`, `LocationId`, `ShiftId`, `AccountId`), `FindByIdAsync`, `FindByNumberAsync`. The status and channel mapping is in `OrdersAdminController.BuildQuery` (private static) — move it next to `OrderQuery`. Money: `IOrderOperationsService.GetMoneyAsync` (`Refundable`, `Outstanding`, `CanRefundAsStoreCredit`) and `IsOwedAsync`. Pay link: `OrderPayLinks.CanPayByLink` plus `IOrderLinkService.CreatePayUrlAsync`. Do not return `CheckoutDetails` raw.
- `refundOrder` → `IOrderOperationsService.RefundAsync(order, amount, reason, restock, actorName, asStoreCredit)` (contract in `Orders.Core`, implementation `OrderOperationsService` in the Orders module). It refunds, in this order: online payments through `ICheckoutRefundService.RequestRefundAsync` → the provider's `ICheckoutPaymentRefundProvider` (Stripe); Pay Later and offline transactions through `ITransactionCommandService.RefundAsync`; gift card and store credit tenders through `ICheckoutTenderLedger.ReturnAsync`; store credit through `IOrderStoreCreditRefunder`. The UI checks `ManageOrders`. Return `Refunded`, `Errors` and `Messages` verbatim (they explain partial, pending and manual refunds).
- `cancelOrder` → `IOrderOperationsService.CancelAsync(order, note, refund, restock, actorName)`. `resendOrderConfirmation` → `ResendConfirmationAsync` (the UI also checks `OrderConfirmationSender.CanSend`). `addTimelineNote` → `ITimelineService.AddAsync`, as the order page's composer (`TimelineController.Add`, with `OrderTimelineAccess.CanAddAsync`).
- Drafts: `DraftOrderService.PriceAsync`, `SaveAsync(existing, DraftOrderInput, actorName)` (returns the order and problems) and `SendInvoiceAsync` (module class). The controller's `ToInput` (line ids, at most 100 lines, quantity clamp, price parsing, pay-by date as noon UTC) and its commit with `ConcurrencyException` handling need a shared home. Only an order with `Invoice` set and status `Draft` can be edited.
- The headless Orders API (`OrderAdminApiEndpoints`: list, get, get by number, refund, cancel with `ManageOrders`) is a ready model for inputs and outputs (`Api/OrderApiModels.cs`).
- `listOrders` and `getOrder` are the most broadly useful tools of this group; if the main assistant gets any commerce tool directly, it should be these two.

**Test prompts:**

- "Show me today's paid orders."
- "What's the status of order 1042, and has it shipped?"
- "Refund 20 dollars on order 1042 because the box arrived damaged."
- "Cancel order 1050, refund it in full and put the items back in stock."
- "Create an order for jane@example.com with two Classic Mugs and email her the invoice."

## Returns — `CrestApps.OrchardCore.Orders.Returns`

**What an admin can do in the UI:**

- Commerce → Returns (`ReturnsAdminController.Index`, `ManageOrders`): list, search, and filter Open / Requested / Approved / Received / Completed / Declined / Withdrawn / All.
- A return's page (`Detail`): its lines and reasons, the order, what the order can still refund, the suggested refund, the return instructions.
- Approve with a message (emails the buyer how to send the items back), Decline with a required reason (emails the buyer), Receive (choose which lines go back into stock and at which location), Refund an amount (refunds the order, closes the return, emails the buyer), mark Exchanged with a message (closes it, emails the buyer).
- Settings → Commerce → Returns (`ReturnSettingsDisplayDriver`): return window in days, reasons, allow exchanges, instructions.

**Already covered:** nothing for returns. `ReturnSettings` goes through the generic settings tools.

**Settings groups:** `ReturnSettings` / group `returns` / permission `ManageOrders` / secrets: none.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listOrderReturns` | Read | no | `ManageOrders` | Lists buyers' return requests with number, order, customer, status, whether a refund or an exchange is wanted, and quantity. Filters by text and status (open by default), with paging. | OrdersAgent |
| `getOrderReturn` | Read | no | `ManageOrders` | Returns one return request with its lines and reasons, the buyer's comment, its order, what the order can still refund and the suggested refund for the returned items. Use it before deciding, receiving or refunding a return. | OrdersAgent |
| `updateOrderReturnStatus` | External | yes | `ManageOrders` | Approves a return, declines it (a reason is required), or closes an exchange once the replacement is on its way. Each of these emails the buyer, with the message given. | OrdersAgent |
| `receiveOrderReturn` | Write | no | `ManageOrders` | Records that a return's items came back and puts the chosen lines back into stock, at a named location or where they were sold from. It does not refund. | OrdersAgent |
| `refundOrderReturn` | External | yes | `ManageOrders` | Refunds an amount of the order for an approved or received return, closes the return and emails the buyer. The amount cannot exceed what the order can still refund and the refund cannot be undone. | OrdersAgent |

**Implementation notes:** `IOrderReturnStore.PageAsync(OrderReturnQuery { Search, Status, All })`, `FindByIdAsync`; `OrderReturnService.ApproveAsync`, `RejectAsync`, `ReceiveAsync(orderReturn, restockLineIds, locationId, actorId, actorName)`, `RefundAsync(orderReturn, amount, actorName)` (which calls `OrderOperationsService.RefundAsync`, so money moves exactly as in `refundOrder`), `CompleteExchangeAsync`; `OrderReturnPolicy.GetItemsValue` for the suggested refund; locations from `IEnumerable<IFulfillmentLocationProvider>`. The controller's `ActAsync` wrapper (cancel the session when the step is refused, commit, catch `ConcurrencyException`) is private and must be shared. Every status change emails through `OrderReturnEmailSender`.

**Test prompts:**

- "Any return requests waiting for me?"
- "Approve return R-1007 and tell the buyer to use the prepaid label."
- "The items for return R-1007 arrived; put them back in stock at the main warehouse."
- "Refund 35 dollars for return R-1007."

## Gift Cards — `CrestApps.OrchardCore.Orders.GiftCards`

**What an admin can do in the UI:**

- Commerce → Gift cards (`GiftCardsAdminController`, `ManageGiftCards`): list, search and filter Active / Used up / Expired / Disabled.
- Create a card: value, currency, an optional code of 8 to 32 letters and digits (otherwise generated), expiry, recipient name and email, note, and optionally email it with a message.
- A card's page: code, initial value, balance, the order that bought it, its activity; change enabled, expiry, recipient and note; adjust the balance up or down with a required reason (`Adjust`); email the card to its recipient again (`Email`).
- Products sell gift cards through the `GiftCardPart`; buyers pay with a card at checkout (storefront).

**Already covered:** content tools cover the `GiftCardPart` on a product. Nothing covers the cards themselves.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listGiftCards` | Read | no | `ManageGiftCards` | Lists gift cards with the last characters of the code, balance and initial value, currency, status (active, used up, expired, disabled), expiry and recipient. Filters by text and status, with paging. | PromotionsAgent |
| `getGiftCard` | Read | no | `ManageGiftCards` | Returns one gift card with its balance, recipient, note, the order that bought it and its full activity (issued, spent, returned, adjusted, with reasons and who). The full code is returned only when explicitly asked for. | PromotionsAgent |
| `issueGiftCard` | External | yes | `ManageGiftCards` | Creates a gift card worth an amount in a currency, with an optional own code, expiry, recipient and note, and optionally emails it to the recipient with a message. It creates money the holder can spend at checkout. | PromotionsAgent |
| `updateGiftCard` | Write | no | `ManageGiftCards` | Changes a gift card's enabled flag, expiry, recipient name and email, and note. It does not change the balance. | PromotionsAgent |
| `adjustGiftCardBalance` | External | yes | `ManageGiftCards` | Adds to a gift card's balance, or takes from it with a negative amount, with a required reason that is kept in the card's activity. It is refused while the card is being used at a checkout. | PromotionsAgent |
| `emailGiftCard` | External | yes | `ManageGiftCards` | Emails a gift card with its code to its saved recipient again. The card must have a recipient email. | PromotionsAgent |

**Implementation notes:** `IGiftCardStore.PageAsync(GiftCardQuery { Search, Status })`, `FindByIdAsync`, `UpdateAsync`; `GiftCardService.IssueAsync(value, currency, reason, configure, code, actor)` (returns null when the code is taken) and `AdjustAsync(itemId, amount, reason, actor)` (returns null while a checkout holds the card) in `Orders.Core`; `GiftCardEmailSender.SendAsync(card, message)` in the module. Validation of the create form (value above zero, three-letter currency, code length through `GiftCardCodes.Normalize`, expiry in the future, recipient email when emailing) is in the controller and must be repeated or extracted. The code is a bearer credential worth money: mask it by default (`GiftCard.LastCharacters`) and never put it in logs or tool traces.

**Test prompts:**

- "Issue a 50 dollar gift card for maria@example.com and email it to her with a thank-you note."
- "How much is left on the gift card ending in 7Q2K?"
- "Add 10 dollars to that gift card as an apology for the late delivery."
- "Disable the gift card we issued to the wrong address."

## Markets — `CrestApps.OrchardCore.Markets`

**What an admin can do in the UI:**

- Commerce → Markets (`MarketsAdminController`, `ManageMarkets`): list; create and edit a market (name, two-letter countries that no other market has, currency, exchange rate, price rounding None / Whole units / End in .99 / End in .95, culture, prices include tax, enabled); delete (its shoppers then see the store's own prices).
- On each product: "not sold in" markets (`ProductMarketsPart.NotSoldIn`).
- Storefront only: the market picker (`MarketController.Choose`).

**Already covered:** recipe step `Markets` (through `importOrchardCoreRecipe`) adds or updates markets with the admin screen's checks. Content tools cover `ProductMarketsPart`. There is no settings page.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listMarkets` | Read | no | `ManageMarkets` | Lists the markets the store sells to, each with its countries, currency, exchange rate, price rounding, language, whether prices include tax, and whether it is enabled. | CatalogAgent |
| `saveMarket` | Write | no | `ManageMarkets` | Adds a market or changes one: name, two-letter country codes (a country can belong to only one market), currency, exchange rate, price rounding, language, prices with or without tax, enabled. Shoppers in its countries see and pay prices in its currency as soon as it is saved. | CatalogAgent |
| `deleteMarket` | Destructive | yes | `ManageMarkets` | Deletes a market. Shoppers in its countries then see the store's own prices and currency. | CatalogAgent |

**Implementation notes:** `IMarketStore` (`ICatalog<Market>` plus `PageAsync`), model `Market`, permission class `MarketsPermissions` — all in the Markets module assembly, so the tools must live there. The checks (name, country codes unique across markets, currency code, positive exchange rate) exist twice, in `MarketsAdminController.ValidateAsync` / `Apply` (private) and in `MarketsStep`; extract one validator and use it from the tool as well.

**Test prompts:**

- "Which markets do we sell to and in which currencies?"
- "Add a Europe market for Germany, Austria and France in EUR at a rate of 0.92, prices ending in .99 and including tax."
- "Turn off the UK market for now."

## Taxation — `CrestApps.OrchardCore.Taxation`, `CrestApps.OrchardCore.Taxation.TaxJar`

**What an admin can do in the UI (all `ManageTaxation`):**

- Commerce → Taxation → Categories (`TaxCategoriesController`): list, search, create, edit, delete (name, code, parent code, description, external codes).
- Commerce → Taxation → Types (`TaxTypesController`): list, create, edit, delete (name, description).
- Commerce → Taxation → Jurisdictions (`TaxJurisdictionsController`): list, create, edit, delete (name, code, level, country, region, county, city, postal code, parent, effective dates).
- Commerce → Taxation → Rules (`TaxRulesController`): list, create for a chosen calculation method (the rule's source: Percentage, FixedAmount, PerUnit, PerWeight, PerVolume, Progressive, Threshold, TaxTable), edit, delete (name, enabled, priority, tax type, tax name and code, jurisdiction, category code, customer type, rate or fixed amount or tax table, included in price, compound, reverse charge, applies to shipping, minimum and maximum with basis, effective dates).
- Commerce → Taxation → Tables (`TaxTablesController`): list, create, edit, delete (name, effective dates, rows of minimum, maximum, rate, fixed amount, base amount).
- Settings → Commerce → Tax origin: the address the store sells from. Settings → Commerce → TaxJar: token, sandbox, the countries TaxJar works tax out for.
- On each product: the Taxation part (classification).

**Already covered:** recipe steps `TaxCategory`, `TaxType`, `TaxJurisdiction`, `TaxRule`, `TaxTable` (through `importOrchardCoreRecipe`) create or update each kind; steps `MerchantTaxRegistration` and `ExemptionCertificate` exist too, and those two record kinds have no admin screen in this group (only recipe and deployment steps). Content tools cover the Taxation part. The settings go through the generic settings tools. Tax types are two fields (name, description) and normally seeded, so no save tool is proposed for them: use the `TaxType` recipe step.

**Settings groups:** `TaxOriginSettings` / group `tax-origin` / permission `ManageTaxation` / secrets: none. `TaxJarSettings` / group `taxjar` / permission `ManageTaxation` / secrets: `ApiKey` (data-protected; the form has `ApiKey` and `RemoveApiKey`, and saving refreshes `TaxJarOptions`).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listTaxRecords` | Read | no | `ManageTaxation` | Lists the store's tax setup of one kind — categories, types, jurisdictions, rules or tables — with every field, optionally filtered by name, plus the calculation methods a rule can use. Use it to understand how tax is worked out and to get the ids and codes a rule refers to. | StoreSetupAgent |
| `saveTaxCategory` | Write | no | `ManageTaxation` | Adds or changes a tax category (name, code, parent code, description, codes used by outside tax services). Products and rules refer to a category by its code. | StoreSetupAgent |
| `saveTaxJurisdiction` | Write | no | `ManageTaxation` | Adds or changes a tax jurisdiction: name, code, level, country, region, county, city, postal code, parent and the dates it is in effect. Rules apply to a jurisdiction. | StoreSetupAgent |
| `saveTaxTable` | Write | no | `ManageTaxation` | Adds or changes a tax table: name, effective dates and its rows of minimum, maximum, rate, fixed amount and base amount. Table-based rules look their rate up in it. | StoreSetupAgent |
| `saveTaxRule` | Write | no | `ManageTaxation` | Adds or changes a tax rule: the calculation method (chosen at creation and fixed afterwards), tax type and name, jurisdiction, category, customer type, rate or amount or table, priority, whether it is included in the price, compounds, reverse-charges or applies to shipping, thresholds and effective dates. It changes what every later checkout is charged. | StoreSetupAgent |
| `deleteTaxRecord` | Destructive | yes | `ManageTaxation` | Deletes one tax category, type, jurisdiction, rule or table by kind and id. Rules that referred to it stop matching, so later checkouts may be taxed differently. | StoreSetupAgent |

**Implementation notes:** Named catalogs through `INamedCatalogManager<TaxCategory>`, `<TaxType>`, `<TaxJurisdiction>`, `<TaxTable>` and `INamedSourceCatalogManager<TaxRule>` (models in `Taxation.Abstractions/Models`); a rule is created with `NewAsync(methodName)` where the method must be in `TaxCalculationMethodOptions.Methods`. The controllers validate with `CatalogEntryValidation.ValidateAsync(manager, model, updater, …)` plus the handlers `TaxCategoryHandler`, `TaxTypeHandler`, `TaxJurisdictionHandler`, `TaxRuleHandler`, `TaxTableHandler`; the per-method fields of a rule are bound by `TaxRuleMethodDisplayDriver`, so the tool needs the same per-method mapping (the recipe step `TaxRuleStep` is the model to follow). There is no "try a tax calculation" page, so no calculation tool is proposed (`ITaxService.CalculateAsync` exists if one is wanted). Tax changes affect money on every later order; they are `Write` by the rules but see Open questions.

**Test prompts:**

- "How is sales tax set up for Texas?"
- "Add a tax category Clothing with code CLOTH."
- "Create a 7 percent sales tax rule for Florida that also applies to shipping."
- "Delete the old 2019 VAT rule."

## Shipping (zones, methods, settings) — `CrestApps.OrchardCore.Shipping`

**What an admin can do in the UI (`ManageShipping`):**

- Commerce → Shipping (`ShippingZonesController`): list and search zones; create, edit, delete a zone (name, position, countries, regions, rest of world).
- Inside a zone: add a method of one provider (Flat rate, Table rate, Free shipping, Local delivery, Carrier rates), edit it (name, description, enabled, position, currency, tax category, shipping-class surcharges, and the provider's own settings: flat amount and per-item amount; table basis with rows and a maximum; free from a minimum subtotal; local delivery postal codes, amount, free-from and minimum; carrier list, maximum rates, markup, fallback amount), delete it.
- "Try your rates" (`Rates`): which zone an address falls in and what each method would charge for a test parcel (country, region, items, subtotal, weight, shipping class, currency), without placing an order.
- Settings → Commerce → Shipping: weight unit, shipping classes, carriers with tracking links, send shipped emails, pickup locations, ship-from address, default parcel size, packaging weight; the default carrier provider; EasyPost (enable, API key; saving registers the tracking webhook at EasyPost).
- On each product: the Shipping part (weight, dimensions, shipping class).

**Already covered:** recipe step `ShippingZones` (entries `Zones`, matched by name, through `importOrchardCoreRecipe`) creates or updates zones with their methods. Content tools cover the Shipping part. The settings go through the generic settings tools. Report "Shipping performance" is registered with the Reports module.

**Settings groups (all on group `shipping`, permission `ManageShipping`):** `ShippingSettings` / secrets: none. `CarrierProviderSettings` (`DefaultProviderName`) / secrets: none. `EasyPostSettings` / secrets: `ApiKey`, `WebhookSecret` (both data-protected; `WebhookId` and `WebhookUrl` are set by the site, not typed). Saving EasyPost settings calls EasyPost to register or replace the webhook (`RegisterWebhookAsync`), so that save is an external action.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listShippingZones` | Read | no | `ManageShipping` | Lists the shipping zones in order with their countries and regions and, for each, its methods with provider, name, enabled flag and rate settings, plus the method providers that can be added. Use it to see what shipping costs where and to get zone and method ids. | StoreSetupAgent |
| `saveShippingZone` | Write | no | `ManageShipping` | Adds a shipping zone or changes its name, position, countries, regions and whether it covers the rest of the world. It does not change the zone's methods. | StoreSetupAgent |
| `deleteShippingZone` | Destructive | yes | `ManageShipping` | Deletes a shipping zone with all its methods. Addresses it covered then fall to another zone or cannot be shipped to. | StoreSetupAgent |
| `saveShippingMethod` | Write | no | `ManageShipping` | Adds a method to a zone for one provider (flat rate, table rate, free shipping, local delivery or carrier rates) or changes an existing one: name, description, enabled, position, currency, tax category, shipping-class surcharges and the provider's own rate settings. The provider of an existing method cannot be changed. | StoreSetupAgent |
| `deleteShippingMethod` | Destructive | yes | `ManageShipping` | Removes one method from a shipping zone. Buyers in that zone no longer see it at checkout. | StoreSetupAgent |
| `testShippingRates` | Read | no | `ManageShipping` | Shows which zone a country and region fall in and what each of its methods would charge for a test parcel of a given item count, subtotal, weight and shipping class, without placing an order. Use it to check rates after changing zones or methods; with carrier rates it asks the carrier for a live quote. | StoreSetupAgent |

**Implementation notes:** `INamedCatalogManager<ShippingZone>` / `INamedCatalog<ShippingZone>`; a zone holds `Methods` (`ShippingMethod` is an `Entity`: its provider settings are `FlatRateSettings`, `TableRateSettings`, `FreeShippingSettings`, `LocalDeliverySettings`, `CarrierRateSettings` put on the entity). Method editing is done by display drivers (`ShippingMethodDisplayDrivers`, `ShippingMethodSettingsDisplayDriver`) and `NewMethod` / `FindProvider` are private to the controller, so the tool needs its own per-provider mapping and checks — this nested structure is the reason for a dedicated method tool rather than the recipe step, which replaces a zone's whole method list. Providers come from `IEnumerable<IShippingRateProvider>` (`Name`, `DisplayName`; names in `ShippingConstants.Providers`). Rates test: `IShippingRateService.FindZoneAsync(destination)` and `GetRatesAsync(ShippingRateRequest)` as `ShippingZonesController.Rates` builds it.

**Test prompts:**

- "What do we charge to ship to Canada?"
- "Add a Europe zone for Germany, France and Spain with a flat rate of 12 euros."
- "Make shipping free over 75 dollars in the US zone."
- "What would a 2 kg parcel worth 60 dollars cost to send to California?"

## Shipping (shipments and labels) — `CrestApps.OrchardCore.Shipping`, `CrestApps.OrchardCore.Shipping.EasyPost`, `CrestApps.OrchardCore.Shipping.Api`

**What an admin can do in the UI (`FulfillOrders`):**

- On an order's page (`OrderShipmentsDisplayDriver`): what is left to ship and the shipments so far with status, carrier, tracking and tracking events.
- Create a shipment of some or all remaining lines, shipped now or kept to pack (`ShipmentsAdminController.Create`); mark a pending shipment shipped with carrier, tracking number and link (`Ship`); mark delivered (`Deliver`); mark returned so its items can ship again (`Return`); remove a shipment that has not left (`Delete`).
- Buy a carrier label for a pending shipment (`ShipmentLabelsAdminController`): weigh the parcel (pre-filled from the items and packaging weight), get the carriers' rates (`Rates`), buy one (`Buy`) — the shipment is then shipped with the label's carrier and tracking number and the label can be printed.
- Print a packing slip for a shipment (Orders `PackingSlip`).
- Automatic: the shipped email when "send shipped emails" is on (`ShippedEmailShipmentHandler`), EasyPost tracking updates by webhook, workflow shipment events, commerce webhooks.

**Already covered:** nothing. The workflow tools cover the shipment events.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `getOrderFulfillment` | Read | no | `FulfillOrders` | Returns, for one order, the lines and quantities still to ship and its shipments with number, status, lines, carrier, tracking number and link, tracking events, label cost and dates. Use it before creating or changing a shipment. | OrdersAgent |
| `createShipment` | Write | no | `FulfillOrders` | Creates a shipment to pack for a paid order from some or all of the lines still to ship, with an optional note, and leaves it pending. Use `shipShipment` when it leaves. | OrdersAgent |
| `shipShipment` | External | yes | `FulfillOrders` | Marks a pending shipment as shipped with its carrier, tracking number and optional tracking link; it can also create and ship in one step everything still to ship on an order. The buyer is emailed that the order is on its way when shipped emails are on. | OrdersAgent |
| `updateShipmentStatus` | Write | no | `FulfillOrders` | Marks a shipped shipment as delivered, or as returned so its items count as not shipped and can be shipped again. | OrdersAgent |
| `deleteShipment` | Destructive | yes | `FulfillOrders` | Removes a shipment that has not left yet and puts its items back among those still to ship. | OrdersAgent |
| `getShipmentLabelRates` | External | yes | `FulfillOrders` | Asks the default carrier provider (EasyPost) what each carrier would charge to send a pending shipment, from its weight and parcel size, and returns the rates with a quote id. It needs a ship-from address and the order's shipping address; nothing is bought. | OrdersAgent |
| `buyShipmentLabel` | External | yes | `FulfillOrders` | Buys the chosen carrier label for a pending shipment from a quote, which costs money on the carrier account, then marks the shipment shipped with the label's carrier and tracking number and returns the label link. A bought label cannot be refunded from here. | OrdersAgent |

**Implementation notes:** `IShipmentStore.ListByOrderAsync`, `FindByIdAsync`; `IShipmentService.GetRemainingAsync(order)`, `CreateAsync(order, lines, ShipmentDetails, ship)`, `ShipAsync`, `DeliverAsync`, `ReturnAsync`, `DeleteAsync` (all in `Shipping.Core`, results as `ShipmentResult` with `ShipmentError`). Labels: `ICarrierProviderResolver.GetDefaultAsync()`, `ICarrierProvider.QuoteAsync(CarrierShipmentRequest)` and `BuyLabelAsync(quoteId, rateId)` (EasyPost: `EasyPostCarrierProvider` in the Shipping module); the parcel weighing (`WeighAsync` using `ShippingOrderRateService.BuildRequestAsync`), the ship-from fallback to the store profile address, the unit conversion and the "label bought but the shipment changed" recovery message are private to `ShipmentLabelsAdminController` and must be extracted. `getShipmentLabelRates` is marked `External` only because it calls the carrier service; it buys nothing, so its approval could be relaxed. There is no cross-order shipment list in the store (`IShipmentStore` has no paging query); "what still has to ship" is answered by the Unfulfilled orders report or by `listOrders` with the order's `FulfillmentStatus` — adding a fulfilment-status filter to `OrderQuery` would make that a single call. These tools live in the Shipping module (they cannot be part of `getOrder`, which is in Orders).

**Test prompts:**

- "What's left to ship on order 1042?"
- "Ship order 1042 with UPS, tracking number 1Z999AA10123456784."
- "Pack the two mugs from order 1051 as a separate shipment."
- "Get label rates for the pending shipment on order 1051, 1.2 kg."
- "Mark shipment 2 of order 1042 as delivered."

## Fulfillment Partners — `CrestApps.OrchardCore.Fulfillment`, `CrestApps.OrchardCore.Fulfillment.Printify`

**What an admin can do in the UI (`ManageFulfillmentPartners`):**

- Settings → Commerce → Fulfillment partners (`FulfillmentPartnersDisplayDriver`): the list of partners whose features are on and whether each is connected.
- Printify section (`PrintifySettingsDisplayDriver`): paste or remove the access token, choose the shop; "Test connection" (`PrintifyAdminController.Test`, POST) calls Printify with the saved token and reports whether the chosen shop can be used.

**Already covered:** `PrintifySettings` goes through the generic settings tools (the token is a secret).

**Settings groups:** the page is group `fulfillment-partners` / permission `ManageFulfillmentPartners`. `PrintifySettings` (`Token`, `ShopId`, `ShopTitle`) / secrets: `Token` (data-protected; the form has `Token` and `RemoveToken`, and saving calls Printify to list the account's shops and pick or validate the shop).

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listFulfillmentPartners` | Read | no | `ManageFulfillmentPartners` | Lists the fulfillment partners whose features are enabled (such as Printify) and whether each has saved credentials and a chosen account. It reads saved settings only and does not call the partner. | StoreSetupAgent |
| `testFulfillmentPartnerConnection` | External | yes | `ManageFulfillmentPartners` | Calls one fulfillment partner with the saved credentials and reports whether the chosen account can be used, with the partner's message. Use it after the credentials or the chosen account change. | StoreSetupAgent |

**Implementation notes:** `IEnumerable<IFulfillmentProvider>` (`Name`, `DisplayName`, `IsConnectedAsync()`, `TestConnectionAsync()`), contract in `Fulfillment.Abstractions`; both tools belong in the Fulfillment module and work for every provider, so Printify needs none of its own. The test only reads from the partner; it is `External` by the rules but its approval could be relaxed.

**Test prompts:**

- "Is Printify connected?"
- "Test the Printify connection."

## Stripe — `CrestApps.OrchardCore.Stripe`

**What an admin can do in the UI (`ManageStripeSettings`):**

- Settings → Payments → Stripe (`StripeSettingsDisplayDriver`): live or test mode, publishable keys, whether each secret key and webhook secret is set (values supplied by application configuration are shown as coming from configuration), the connected account ids.
- "Connect" (`StripeConnectController.Connect`, POST): verifies the submitted or stored secret key for the live or test environment and creates the webhook at Stripe, saving the account id and the webhook signing secret. "Disconnect" (`Disconnect`, POST): removes the webhook at Stripe and clears the stored credentials for that environment.
- Workflow events for Stripe (payment succeeded, failed, canceled, refunded, dispute created, subscription created, request failed).
- Storefront only: saved payment methods in the buyer's account. API only: Stripe Terminal readers for the till (`StripeTerminalApiEndpoints`: list, pair, present a test card), with no admin screen.

**Already covered:** recipe step `StripeSettings` (through `importOrchardCoreRecipe`) imports keys in clear text and protects them; the workflow tools cover the events. Refunds through Stripe are made by `refundOrder` and `refundPayment`, not by a Stripe tool.

**Settings groups:** `StripeSettings` / group `stripe` / permission `ManageStripeSettings` / secrets: `LivePrivateSecret`, `LiveWebhookSecret`, `TestPrivateSecret`, `TestWebhookSecret` (data-protected, purpose `StripeSettings`); `LiveAccountId`, `LiveWebhookId`, `TestAccountId`, `TestWebhookId` are set by Connect, not typed. Values present in application configuration (`StripeConfigurationOptions`) override the stored ones and cannot be changed from the site.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `getStripeConnectionStatus` | Read | no | `ManageStripeSettings` | Reports whether Stripe is in live or test mode, whether an account is connected for each, the connected account id, and which keys are set and whether they come from the site or from application configuration. No key or secret is ever returned. | PaymentsAgent |
| `disconnectStripe` | Security | yes | `ManageStripeSettings` | Disconnects the Stripe account of the live or the test environment: removes the webhook at Stripe and clears the stored keys for it. Checkout can no longer take card payments in that environment until an administrator connects again on the Stripe settings page. | PaymentsAgent |

**Implementation notes:** `IStripeConnectService.IsConnectedAsync(isLive)` and `DisconnectAsync(isLive)` (Stripe module), `StripeSettings` and `StripeConfigurationOptions.GetKeys(isLive)` for the status. Connecting is deliberately not a tool: it needs the secret key, and a secret must not pass through a chat or a model; the tool answer should send the administrator to Settings → Payments → Stripe. The same reasoning applies to the generic settings tools (never accept the four secret fields) and is a risk for `importOrchardCoreRecipe`, which can run the `StripeSettings` step with clear-text keys (see Open questions).

**Test prompts:**

- "Is Stripe connected, and are we in live or test mode?"
- "Disconnect the Stripe test account."

## Transactions — `CrestApps.OrchardCore.Transactions`, `CrestApps.OrchardCore.Transactions.Notification`, `CrestApps.OrchardCore.Transactions.Receipts`

**What an admin can do in the UI:**

- Commerce → Transactions (`AdminController.Index`, `ManageTransactions`): the report of what is owed and paid; search, filter by status and by source.
- A transaction's page (`Detail`): amounts (total, paid, adjusted, outstanding, refunded), owner or guest, what it paid for, due date, invoice number, the audit timeline, receipts.
- On that page (`ManageTransactions`): record a payment taken outside the site with amount, reference and note (`RecordPayment`); mark as fully paid (`MarkPaid`); cancel (`Cancel`); lower what is owed as a discount, waiver, credit or write-off with a reason (`Adjust`); send the invoice now with its pay link (`SendInvoice`); send a payment reminder now (`SendReminder`, needs the Transaction Reminders feature); add a note (`AddNote`).
- Printable invoice and receipt pages (`TransactionInvoiceController`, `TransactionReceiptController`).
- Commerce → My Transactions (`TransactionController`, `ViewOwnTransactions`): the signed-in person's own statement and paying online.
- Settings → Commerce → Transactions (`TransactionReminderSettingsDisplayDriver`, `ManageTransactionSettings`): reminders on or off, first delay, interval, maximum, upcoming-payment reminder.
- Background task "Transaction Payment Reminders".

**Already covered:** nothing for transactions (no recipe step). `TransactionReminderSettings` goes through the generic settings tools.

**Settings groups:** `TransactionReminderSettings` / group `transactions` / permission `ManageTransactionSettings` / secrets: none.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listTransactions` | Read | no | `ManageTransactions` | Lists transactions (what customers owe or paid) with title, owner, source, status, total, paid, outstanding, due date and invoice number. Filters by text, status (outstanding, pending, partially paid, paid, canceled, failed, abandoned, refunded) and source, with paging. | PaymentsAgent |
| `getTransaction` | Read | no | `ManageTransactions` | Returns one transaction with its amounts, owner or guest contact, what it paid for (such as an order), due date, reminders sent, its timeline of events, and links to its invoice and payment receipts. Use it before recording a payment, adjusting, canceling or chasing it. | PaymentsAgent |
| `recordTransactionPayment` | Destructive | yes | `ManageTransactions` | Records money received outside the site against a transaction — an amount with a reference and note, or marks the whole balance as paid. No money moves, but the entry cannot be removed afterwards and it can trigger a receipt to the customer. | PaymentsAgent |
| `adjustTransaction` | Destructive | yes | `ManageTransactions` | Lowers what is owed on a transaction without money being received, as a discount, waiver, credit or write-off, with a reason. The adjustment stays on the timeline and cannot be removed. | PaymentsAgent |
| `cancelTransaction` | Destructive | yes | `ManageTransactions` | Cancels an outstanding transaction so it is no longer collected or reminded, with an optional reason. It cannot be reopened. | PaymentsAgent |
| `sendTransactionNotice` | External | yes | `ManageTransactions` | Sends the transaction's owner either its invoice with the link that pays it, or a payment reminder. A reminder needs the Transaction Reminders feature and an outstanding balance. | PaymentsAgent |
| `addTransactionNote` | Write | no | `ManageTransactions` | Adds an internal note to a transaction's timeline under the current user's name. | PaymentsAgent |

**Implementation notes:** `ITransactionManager.PageAsync(page, pageSize, TransactionQuery)` and `FindByIdAsync`; the status filter mapping is `TransactionStatusFilter.ApplyTo(query)` and the sources come from `TransactionSourceOptions` (both used by the controller). Commands: `ITransactionCommandService.RecordOfflinePaymentAsync`, `MarkPaidAsync`, `CancelAsync`, `AdjustAsync(transactionId, amount, TransactionAdjustmentKind, reason)`, `SendInvoiceAsync` (contract in `Transactions.Abstractions`; results as `TransactionCommandResult` with `Errors`). Reminder: `ITransactionReminderService.SendReminderAsync` (optional service) guarded by `TransactionStateMachine.CanSendReminder`, then save the transaction. Adding a note and the optimistic-concurrency handling (`TrySaveAsync`) are written inline in `AdminController` and should move into the command service (`AddNoteAsync`). Reference text: `ICheckoutReferenceDescriber`. Owner name: `TransactionOwnerNames`. `ITransactionCommandService.RefundAsync` and `ChargeSavedPaymentMethodAsync` have no button on this page (refunds are made from the order or from the payments ledger; the charge is server-only), so neither is a tool here. The three ledger writes are marked `Destructive` because they are permanent financial records, not because they delete anything.

**Test prompts:**

- "Who still owes us money, and what's overdue?"
- "Record a 250 dollar bank transfer on invoice INV-0042, reference WIRE-8831."
- "Send a payment reminder for the Acme Corp invoice."
- "Write off the remaining 12 dollars on that transaction as a goodwill discount."

## Payments, Refunds and Payment Issues ledgers — `CrestApps.OrchardCore.Transactions` (routed only where Checkout is enabled)

**What an admin can do in the UI (`ManageRefunds`):**

- Commerce → Payments (`PaymentsAdminController`): the ledger of payment attempts; filter by state and payment method; open the refund form of a settled payment (already refunded, still refundable) and issue a refund with an amount and reason (`RefundPost`).
- Commerce → Refunds (`RefundsAdminController`): the ledger of refunds; filter by status and method; mark a refund that is waiting for manual review as settled, with the reference of the money moved by hand (`Resolve`).
- Commerce → Payment issues (`PaymentIssuesAdminController`): money operations that failed and must be finished by hand (kinds seen in code: refund failed, gateway subscription change failed, discount redemption failed); open ones by default; mark one resolved with a note (`Resolve`).

**Already covered:** nothing.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listPayments` | Read | no | `ManageRefunds` | Lists payment attempts with date, payment method, state, amount, provider reference, the checkout they belong to, and for settled ones what was already refunded and what can still be refunded. Filters by state, payment method and checkout, with paging. | PaymentsAgent |
| `refundPayment` | External | yes | `ManageRefunds` | Refunds an amount of one settled payment through its payment provider, with a reason. The amount cannot exceed what is still refundable, the refund cannot be undone, and a method that cannot refund automatically is recorded for settling by hand; for an order, prefer `refundOrder`. | PaymentsAgent |
| `listRefunds` | Read | no | `ManageRefunds` | Lists refunds with date, payment method, status (including those waiting to be settled by hand), amount, reason and provider reference. Filters by status, payment method and checkout, with paging. | PaymentsAgent |
| `resolveRefund` | Destructive | yes | `ManageRefunds` | Marks a refund that is waiting for manual review as settled, with the reference of the money returned outside the site. Use it only after the customer was actually paid back; it cannot be undone and it completes the refund on the order or transaction. | PaymentsAgent |
| `listPaymentIssues` | Read | no | `ManageRefunds` | Lists money operations that failed and need a person, with kind, message, error, what they relate to, provider reference and amount; open ones by default. | PaymentsAgent |
| `resolvePaymentIssue` | Write | no | `ManageRefunds` | Marks a payment issue as resolved with a note saying what was done, such as the reference of a manual refund. It only closes the issue; it performs no payment operation. | PaymentsAgent |

**Implementation notes:** `IPaymentAttemptStore.PageAsync(page, pageSize, PaymentAttemptQuery { ProviderKey, State, SessionId, ProviderReference })`, `FindByIdAsync`, `GetBySessionAsync`; `IPaymentRefundStore.PageAsync(…, PaymentRefundQuery { ProviderKey, Status, SessionId })`, `GetByOriginalTransactionAsync`, `FindByIdAsync`, `UpdateAsync`; `IPaymentIssueStore.PageAsync(page, pageSize, status)`, `FindByIdAsync`, `UpdateAsync`. `refundPayment` → `ICheckoutRefundService.RequestRefundAsync(new RequestPaymentRefundContext { SessionId, OriginalTransactionId, Amount, Reason })`, guarded as the controller does: only `PaymentAttemptRefundPolicy.CanRefund(attempt, …)`, amount within settled minus already refunded (`GetRefundedTotalAsync`), no refund while another is `PendingManualReview`, and `InvalidOperationException` turned into "try again". `resolveRefund` is written inline in `RefundsAdminController.Resolve` (set `Succeeded`, `CompletedUtc`, the reference, then `RefundSucceededAsync` on the service provider to run the refund handlers) — extract it to a service. Payment methods for the filter come from `IEnumerable<ICheckoutPaymentProvider>` (`Key`, `DisplayName`).

**Test prompts:**

- "Show me yesterday's failed payments."
- "Refund 15 dollars of the Stripe payment on checkout session X because of a pricing mistake."
- "Are any refunds waiting for me to settle by hand?"
- "I sent that refund by bank transfer, reference BT-5521; mark it settled."
- "Any open payment issues?"

## Point of Sale — `CrestApps.OrchardCore.PointOfSale`, `CrestApps.OrchardCore.PointOfSale.WebRegister`

**What an admin can do in the UI:**

- Commerce → Point of sale → Registers (`RegistersAdminController`, `ManageRegisters`): list; create and edit a register (name, the stock location it sells from, the store's address that taxes its sales, currency, the roles that may sell at it, enabled, its department keys with label and preset amount). There is no delete action; a register is disabled instead.
- Commerce → Point of sale → Shifts (`Shifts`, `Shift`): list shifts, filter by register, open one to see its float, cash movements, sales by tender and department, expected against counted cash, and the closing note.
- Commerce → Point of sale → Departments (`PosDepartmentsAdminController`): list, create, edit, delete a department (name, number, tax category, color, minimum and maximum amount, position, enabled). Past sales keep a deleted department's name.
- Commerce → Point of sale → Web register (`WebRegisterController`, `SellAtRegister`): open, count and close a shift, move cash, ring up products by SKU and amounts by department, take cash and card, void an unpaid sale, print receipts. This is the till itself.

**Already covered:** recipe steps `Registers` and `PosDepartments` (through `importOrchardCoreRecipe`). A register's sales are orders with channel Point of sale, so `listOrders` (filter by channel; `OrderQuery` also has `LocationId` and `ShiftId`) and `getOrder` cover them, and `refundOrder` refunds them.

| Tool | Kind | Approval | Permission | Description | Agent |
| --- | --- | --- | --- | --- | --- |
| `listRegisters` | Read | no | `ManageRegisters` | Lists the registers with name, stock location, store address, currency, the roles that may sell at each, enabled flag, department keys and whether a shift is open now. | PointOfSaleAgent |
| `saveRegister` | Security | yes | `ManageRegisters` | Adds a register or changes one: name, the stock location it sells from, the store address that taxes its sales, currency, the roles whose members may sell at it, enabled, and its department keys. Changing the roles changes who can take money at the register; to stop using a register, disable it. | PointOfSaleAgent |
| `listPosDepartments` | Read | no | `ManageRegisters` | Lists the departments registers ring amounts up in, in order, with number, tax category, color, minimum and maximum amount and enabled flag. | PointOfSaleAgent |
| `savePosDepartment` | Write | no | `ManageRegisters` | Adds a department or changes its name, number, tax category, color, minimum and maximum amount, position and enabled flag. | PointOfSaleAgent |
| `deletePosDepartment` | Destructive | yes | `ManageRegisters` | Deletes a department; registers lose its key. Past sales keep its name on their lines. | PointOfSaleAgent |
| `listRegisterShifts` | Read | no | `ManageRegisters` | Lists shifts, optionally for one register, with who opened and closed them, when, and the opening float; or returns one shift in full with its cash movements, sales count and totals by cash, card and other, refunds, tax, totals by department, and expected against counted cash. Use it to check a till's takings or a cash difference. | PointOfSaleAgent |

**Implementation notes:** The stores (`PosStores.cs`: registers, departments, shifts with `PageAsync`, `FindOpenAsync`), the models (`PosModels.cs`), `PosShiftService.SummarizeAsync(shift)` and the permissions are all in the Point of Sale module assembly, so the tools must live there. Register and department validation and mapping (`ValidateAsync`, `Apply`, `ApplyAsync`, amount parsing) are private to the two admin controllers and are repeated in the recipe steps; extract them. `saveRegister` is `Security` because `Register.Roles` decides who may sell (`PosShiftService.MaySellAtAsync`); if roles were left out of the tool it would be a plain `Write`. No tool is proposed for the web register: opening and closing shifts, counting cash and taking payment are done by a person at the counter with the cash and the card terminal in front of them.

**Test prompts:**

- "Which registers do we have, and is any shift open right now?"
- "Add a register 'Downtown till 2' at the downtown shop location."
- "How much cash should have been in the downtown till when yesterday's shift closed, and what was counted?"
- "Add a department 'Gift wrapping' taxed as a service."

## No tools needed

| Module | Reason | Settings group (if any) |
| --- | --- | --- |
| Product Search (Azure AI Search) — `CrestApps.OrchardCore.Products.AzureAI` | Search provider only: index handlers and a search service (`Handlers/ProductAzureAISearchHandlers.cs`, `Services/AzureAIProductSearchService.cs`); no controller, menu, permission or settings. Its index is an Orchard index profile, managed by the Indexing tools of another group. | none |
| Product Search (Elasticsearch) — `CrestApps.OrchardCore.Products.Elasticsearch` | Same as above for Elasticsearch. | none |
| Product Search (Lucene) — `CrestApps.OrchardCore.Products.Lucene` | Same as above for Lucene. | none |
| Product Comparison, Bundles, Grouped Products, Recommendations — `CrestApps.OrchardCore.Products.Comparison`, `.Bundles`, `.Grouped`, `.Recommendations` | Parts on product content items (`ProductBundlePart`, `ProductGroupPart`, `ProductRecommendationsPart`) and storefront pages; the content tools cover them. | none |
| Carts, Wishlists, Cart API — `CrestApps.OrchardCore.Carts`, `.Wishlists`, `.Api` | No admin screens ("Carts has no screens of its own", `CartReportPermissions`); storefront cart and wishlist, a cleanup background task, and Report Builder data sets guarded by `ManageOrders`. | none |
| Checkout: Test payments and Checkout API — `CrestApps.OrchardCore.Checkout.TestProvider`, `CrestApps.OrchardCore.Checkout.Api` | The test provider is switched by environment and configuration (`TestPaymentProviderOptions`); the API is for headless storefronts. Coupons (same module) have tools above. | `CheckoutSettings` / group `checkout` / permission `ManageCheckoutSettings` / secrets: none |
| Store Profile — `CrestApps.OrchardCore.Commerce.StoreProfile` | A settings page only (name, logo, tax ID, email, phone, address, website, policy links). | `StoreProfileSettings` / group `store-profile` / permission `ManageStoreProfile` / secrets: none |
| Commerce Webhooks — `CrestApps.OrchardCore.Commerce.Webhooks` | The module is a manifest: it turns on the generic Webhooks feature, and Orders, Inventory, Shipping and Customers declare their events (`AddWebhookEvent`). Subscriptions, deliveries and their admin belong to the Webhooks module in another group. | none |
| Back-in-Stock Alerts — `CrestApps.OrchardCore.Inventory.StockAlerts` | Storefront subscribe form and an automatic email when stock returns; the only admin surface is the waiting count on a stock item's page, which `getStockItem` returns. | none |
| Catalog, Inventory, Orders and Shipping APIs — `CrestApps.OrchardCore.Products.Api`, `.Inventory.Api`, `.Orders.Api`, `.Shipping.Api` | Headless JSON endpoints with no admin UI; their staff endpoints are useful models for the tools above. | none |
| TaxJar — `CrestApps.OrchardCore.Taxation.TaxJar` | A provider with only a settings page. | `TaxJarSettings` / group `taxjar` / permission `ManageTaxation` / secrets: `ApiKey` |
| EasyPost — `CrestApps.OrchardCore.Shipping.EasyPost` | A carrier provider with only a settings section; its rates and labels are reached through `getShipmentLabelRates` and `buyShipmentLabel`. | `EasyPostSettings` / group `shipping` / permission `ManageShipping` / secrets: `ApiKey`, `WebhookSecret` |
| Printify — `CrestApps.OrchardCore.Fulfillment.Printify` | A fulfillment provider with a settings section and a test button; the generic `testFulfillmentPartnerConnection` covers the button. | `PrintifySettings` / group `fulfillment-partners` / permission `ManageFulfillmentPartners` / secrets: `Token` |
| Pay Later — `CrestApps.OrchardCore.PayLater` | Settings only (Pay Later, bank transfer, cash on delivery) plus checkout payment providers and a renewal background task. What a buyer owes is a transaction, handled by the Transactions tools (`recordTransactionPayment` marks a bank transfer as received). | `PayLaterSettings`, `BankTransferSettings`, `CashOnDeliverySettings` / group `paylater` / permission `ManageTransactionSettings` / secrets: none |
| Receipts — `CrestApps.OrchardCore.Receipts` | Settings only (header, business name, logo, address, contact, footer, test-payment badge) and the receipt renderer. Receipt links come back from `getTransaction`. | `ReceiptSettings` / group `receipts` / permission `ManageReceiptSettings` / secrets: none |
| Transaction Reminders and Send Payment Receipts — `CrestApps.OrchardCore.Transactions.Notification`, `CrestApps.OrchardCore.Transactions.Receipts` | Behaviour-only features (how reminders and receipts are sent); the manual reminder is `sendTransactionNotice`. | `TransactionReminderSettings` / group `transactions` / permission `ManageTransactionSettings` / secrets: none |
| Point of Sale Web Register — `CrestApps.OrchardCore.PointOfSale.WebRegister` | The till: shifts, cash and card payments are handled by a person at the counter. | none |

## Proposed agents for this group

| Agent | Purpose (one sentence) | Tools | Could merge with |
| --- | --- | --- | --- |
| OrdersAgent | Looks up and acts on orders: notes, refunds, cancellations, draft orders and quotes, returns, and shipping them with or without a carrier label. | `listOrders`, `getOrder`, `addTimelineNote`, `refundOrder`, `cancelOrder`, `resendOrderConfirmation`, `saveDraftOrder`, `sendOrderInvoice`, `listOrderReturns`, `getOrderReturn`, `updateOrderReturnStatus`, `receiveOrderReturn`, `refundOrderReturn`, `getOrderFulfillment`, `createShipment`, `shipShipment`, `updateShipmentStatus`, `deleteShipment`, `getShipmentLabelRates`, `buyShipmentLabel` (20) | The commerce extensions group already expects an `OrdersAgent` for `listOrderDownloads`, `setOrderDownloadAccess` and `getFundraisingCampaignProgress` (23 in total). The seven shipment tools could move to InventoryAgent (a "warehouse" agent, 24 tools) if OrdersAgent grows; PointOfSaleAgent could fold in. |
| InventoryAgent | Answers stock questions and changes stock: counts, receipts, transfers, locations and purchase orders from suppliers. | `listStockItems`, `getStockItem`, `adjustStock`, `transferStock`, `importStockCounts`, `rebuildStockItem`, `syncInventory`, `listStockLocations`, `saveStockLocation`, `deleteStockLocation`, `listPurchaseOrders`, `getPurchaseOrder`, `savePurchaseOrder`, `markPurchaseOrderOrdered`, `receivePurchaseOrder`, `cancelPurchaseOrder`, `deletePurchaseOrder` (17) | CatalogAgent (28 together, too many unless trimmed); a Work Orders or Dispatch agent that consumes parts from stock. |
| CatalogAgent | Manages what the store sells and at what price: products with their variants and sales, currencies, markets, and the shopping feed. | `listProducts`, `saveProductVariants`, `updateProductPricing`, `listCurrencies`, `saveCurrency`, `deleteCurrency`, `listMarkets`, `saveMarket`, `deleteMarket`, `getProductFeedStatus`, `regenerateProductFeedKey` (11), plus the existing content tools it needs to edit products (`getContentItemById`, `getContentItemSchema`, `createOrUpdateContentItem`, `publishContentItem`, `unpublishContentItem`, `cloneContentItem`) | ContentAgent (products are content items); the AgenticCommerceAgent and the reviews tools of the commerce extensions group (`setProductAgentVisibility`, feeds, product reviews). |
| PromotionsAgent | Creates and tracks discounts and stored value: coupons, automatic discounts, generated codes and gift cards. | `listCoupons`, `getCoupon`, `saveCoupon`, `deleteCoupon`, `generateCouponCodes`, `listGiftCards`, `getGiftCard`, `issueGiftCard`, `updateGiftCard`, `adjustGiftCardBalance`, `emailGiftCard` (11) | MarketingAgent of the commerce extensions group (22 together); OrdersAgent only if shipments move out of it. |
| PaymentsAgent | Follows the money: what customers owe, payments, refunds, manual settlements, payment issues and the Stripe connection. | `listTransactions`, `getTransaction`, `recordTransactionPayment`, `adjustTransaction`, `cancelTransaction`, `sendTransactionNotice`, `addTransactionNote`, `listPayments`, `refundPayment`, `listRefunds`, `resolveRefund`, `listPaymentIssues`, `resolvePaymentIssue`, `getStripeConnectionStatus`, `disconnectStripe` (15) | SubscriptionsAgent of the commerce extensions group (subscriptions and installment plans are billed through transactions), as one billing agent if the count allows. |
| StoreSetupAgent | Configures how the store runs: the setup guide, shipping zones and methods, tax categories, jurisdictions, tables and rules, and fulfillment partners. | `getStoreSetupGuide`, `runStoreSetupStep`, `skipStoreSetupStep`, `listShippingZones`, `saveShippingZone`, `deleteShippingZone`, `saveShippingMethod`, `deleteShippingMethod`, `testShippingRates`, `listTaxRecords`, `saveTaxCategory`, `saveTaxJurisdiction`, `saveTaxTable`, `saveTaxRule`, `deleteTaxRecord`, `listFulfillmentPartners`, `testFulfillmentPartnerConnection` (17), plus the generic `listSiteSettingsGroups`, `getSiteSettings`, `updateSiteSettings` for the commerce settings groups listed above | A general site settings agent; the six tax tools could become their own TaxAgent if tax needs longer instructions (the order categories, jurisdictions, tables, rules matters). |
| PointOfSaleAgent | Sets up registers and departments and reports on shifts and their cash. | `listRegisters`, `saveRegister`, `listPosDepartments`, `savePosDepartment`, `deletePosDepartment`, `listRegisterShifts` (6) | OrdersAgent (register sales are orders) or StoreSetupAgent (registers and departments are configuration). |

Total: 97 new tools across 21 modules (17 sections with tools: 32 Read, 31 Write, 16 Destructive, 14 External, 4 Security; 34 need approval); no existing tool is replaced or renamed.

## Open questions

- **Recipe steps against dedicated save tools.** Thirteen of the proposed write tools duplicate what a recipe step already does through `importOrchardCoreRecipe`: `saveCurrency` (`Currencies`), `saveMarket` (`Markets`), `saveStockLocation` (`StockLocations`), `importStockCounts` (`Stock`), `saveCoupon` (`Coupons`), `saveShippingZone` and `saveShippingMethod` (`ShippingZones`), `saveTaxCategory`, `saveTaxJurisdiction`, `saveTaxTable`, `saveTaxRule` (`TaxCategory`, `TaxJurisdiction`, `TaxTable`, `TaxRule`), `saveRegister` (`Registers`), `savePosDepartment` (`PosDepartments`). They are proposed because the recipe tool checks the recipe import permission rather than the domain permission (a Store manager or Marketing user has `ManageCoupons` but not recipe import), gives no typed schema, and several steps replace nested lists wholesale. If the admin widget is only ever used by administrators, dropping these thirteen brings the group to 84 tools. Which is it?
- **Secrets through the recipe tool.** `importOrchardCoreRecipe` can run the `StripeSettings` step, which accepts secret keys in clear text, and site-settings steps for `TaxJarSettings`, `EasyPostSettings` and `PrintifySettings`. Should the recipe tool refuse steps that carry secret fields, the way the generic settings tools will mask them? The same question decides whether a `connectStripe` tool can ever exist; it is not proposed here because the secret key would pass through the model.
- **Irreversible financial records.** `recordTransactionPayment`, `adjustTransaction`, `cancelTransaction` and `resolveRefund` move no money but cannot be undone, so they are marked `Destructive` with approval. Is that the intended reading of the kinds, or should there be a separate `Financial` kind? Conversely `importStockCounts`, `saveTaxRule` and `saveMarket` are plain `Write` by the rules although one call can change many counts or what every later checkout charges; should they require approval?
- **Read-only calls to outside services.** `testFulfillmentPartnerConnection` and `getShipmentLabelRates` are `External` with approval by the rules, but they only read from the partner or carrier. May read-only external calls skip approval?
- **Validation that lives in display drivers.** `createOrUpdateContentItem` bypasses the product editor's rules (negative prices, sale above price, unknown currency, variant generation, duplicate variant SKUs). Should the product rules move into content handlers so every writer is covered, which would also make `updateProductPricing` optional, or are the two narrow product tools the fix?
- **Refactoring before tools.** Purchase orders, markets, registers, departments, stock locations, the product feed key, the store setup progress, manual refund settlement and the commit-and-retry wrapper around stock changes have their logic inside controllers or a settings driver. Is extracting these into services in scope of the tools work, or should those tools wait?
- **Gift card codes and generated coupon codes** are bearer values worth money. The tools mask gift card codes by default and return generated coupon codes only on request; should they ever return full gift card codes to the model, given that chat transcripts are stored?
- **Reports.** Orders registers thirteen reports (`ManageOrders`), Inventory two (`ViewInventory`) and Shipping one (`FulfillOrders`) with the Reports module. This inventory assumes the Reports group proposes a generic `listReports` / `runReport`; if it does not, a `getSalesSummary` read (sales, orders, average order value, refunds for a date range, from `OrderReportAggregator`) should be added to OrdersAgent, because "how were sales last week?" is the most likely commerce question.
- **Records with no admin screen.** Merchant tax registrations and exemption certificates exist only as recipe and deployment steps in this group (`MerchantTaxRegistration`, `ExemptionCertificate`), and Stripe Terminal readers only as API endpoints. They are left out because the goal is parity with the admin UI; say if they should be covered.
- **Checkout settings without an editor.** `CheckoutSettings.DefaultPaymentMethod` and `SessionLifetimeHours` have no editor in this group and `Currency` is only set by the setup guide. Should the generic settings tools expose fields the settings page does not?
- **Direct tools.** `listOrders` and `getOrder` are the two tools here that every merchant conversation is likely to need; should they also be ticked on the main assistant, or stay behind OrdersAgent only?
