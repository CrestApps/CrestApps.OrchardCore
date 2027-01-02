# Inventory decoupling spike (D-23)

WP00-T05. Decision D-23 says Inventory should depend on Commerce Foundation and Products instead of the storefront
Commerce feature, with order, API and webhook integration in `[RequireFeatures]` startups, so a PSA tenant can run
Inventory and Purchase Orders without the store. This spike checked that by compiling, on the throwaway local branch
`professional-services/wp00-inventory-spike` (never merged), against commit `156125843`.

## What the spike changed

1. `src/Modules/CrestApps.OrchardCore.Inventory/Manifest.cs`: the *Inventory* feature depends on
   `CommerceConstants.Features.Foundation` instead of `CommerceConstants.Features.Area` (Products and Contents unchanged).
2. `CrestApps.OrchardCore.Inventory.csproj`: removed the project references to `Commerce.Core`, `Commerce.Api.Core`,
   `Orders.Core` and `Customers.Abstractions`. `Inventory.Core` holds none of them (it references only `Products.Core` and
   `YesSql.Core`), and there is no `Inventory.Abstractions` project.
3. Built the module three times (`dotnet build ... -warnaserror`, the lane flags):
   - **Wave 1:** all four references removed: 44 errors.
   - **Wave 2:** `CrestApps.OrchardCore.Core` added as a direct reference (it only came in transitively through
     `Commerce.Core`): 32 errors.
   - **Wave 3:** the three neutral libraries put back (`Commerce.Core`, `Commerce.Api.Core`, `Customers.Abstractions`),
     only `Orders.Core` removed: 19 errors, all order integration.

The compiler reports declaration errors first and skips method bodies when a file has them, so wave 3 hides three more
uses in method bodies; they were found by reading the code and are listed with *(body)* below.

## Compile errors, the type each needs, and its owner

### Types from `CrestApps.OrchardCore.Core` (came transitively through `Commerce.Core`)

| File | Type needed | Owner |
| --- | --- | --- |
| `Controllers/InventoryAdminController.cs`, `Controllers/PurchaseOrdersAdminController.cs` | namespaces `CrestApps.OrchardCore.Core`, `CrestApps.OrchardCore.Core.Models` (admin controller and list helpers) | `CrestApps.OrchardCore.Core` |
| `Deployments/StockLocationsDeploymentSource.cs` | `CatalogStoreDeploymentSource<,>` | `CrestApps.OrchardCore.Core` (`Core.Deployments`) |
| `Recipes/StockLocationsStep.cs` | `CatalogStoreRecipeStep<>`, `CatalogRecipeLookup<>` | `CrestApps.OrchardCore.Core` (`Core.Recipes`) |
| `Startup.cs` | `SummaryDeploymentStepDisplayDriver<>` (namespace `CrestApps.OrchardCore.Core.Deployments`) | `CrestApps.OrchardCore.Core` |

### Types from `Commerce.Api.Core` (neutral by `ProjectReferenceRulesTests._neutralReferences`)

| File | Type needed | Owner |
| --- | --- | --- |
| `Api/InventoryApiEndpoints.cs`, `Api/InventoryAdminApiEndpoints.cs` | namespace `CrestApps.OrchardCore.Commerce.Api`: `MapCommerceApi`, `ApiPage<T>` | `Commerce.Api.Core` |

### Types from `Commerce.Abstractions` and `Commerce.Core` (neutral; the commerce e-mail building block)

| File | Type needed | Owner |
| --- | --- | --- |
| `Services/StockAlertService.cs` | `ICommerceEmailSender` (namespace `CrestApps.OrchardCore.Commerce.Emails`) | `Commerce.Abstractions` (came transitively through `Commerce.Core` and `Orders.Core`) |
| `Startup.cs` (`StockAlertsStartup`) | `AddCommerceEmailSender()` (namespace `CrestApps.OrchardCore.Commerce.Core`); `AddCommerceEmailKind(...)` | `Commerce.Core`; `Commerce.Abstractions` |

### Types from `Customers.Abstractions`

| File | Type needed | Owner |
| --- | --- | --- |
| `Services/StockAlertPersonalDataContributor.cs`, `Startup.cs` (`StockAlertsStartup`) | `ICommercePersonalDataContributor`, `CommercePersonalDataSubject`, `CommercePersonalDataExportContext`, `CommercePersonalDataAnonymizeContext` (namespace `CrestApps.OrchardCore.Customers.PersonalData`); the service that calls them is registered by Commerce Foundation | `Customers.Abstractions` |

### Types from `Orders.Core` (the real coupling; wave 3)

| File | Type needed | Owner |
| --- | --- | --- |
| `Startup.cs` (`OrdersStartup`) | `OrderConstants.Features.Orders` (for `[RequireFeatures]`) | `Orders.Core` |
| `Startup.cs` (`OrdersStartup`) *(body)* | `IOrderEventHandler` | `Orders.Core` (`Services/IOrderEventHandler.cs`) |
| `Startup.cs` (main `Startup`) *(body)* | `IFulfillmentLocationProvider` (registration of `InventoryLocationService` as the provider) | `Orders.Core` (`Services/IFulfillmentLocationProvider.cs`); consumed by Orders returns and Shipping settings |
| `Handlers/InventoryOrderEventHandler.cs` | `OrderEventHandlerBase`, `OrderCreatedContext`, `OrderPaidContext`, `OrderCanceledContext`, `OrderRefundedContext`, `OrderLinesChangedContext`, `OrderReturnedContext`, `Order` | `Orders.Core` (`Services/IOrderEventHandler.cs`, `Models/Order.cs`) |
| `Services/InventoryLocationService.cs` | `IFulfillmentLocationProvider`, `FulfillmentLocation` | `Orders.Core` |
| `Services/InventoryAvailabilityProvider.cs` *(body)* | `IOrderStore.ListUnpaidByCartAsync` (resolved optionally with `GetService`, to count a cart's own holds as available) | `Orders.Core` (`Services/OrderStore.cs`) |

Views compile cleanly: no `.cshtml` under Inventory imports a removed namespace (`_ViewImports.cshtml` uses only Orchard
Core and Inventory namespaces).

## Where each piece moves

| Piece | Moves to | Why |
| --- | --- | --- |
| Feature dependency | `CommerceConstants.Features.Foundation` in the Inventory manifest | Foundation registers the Commerce admin menu the Inventory and Purchase Orders pages sit under, the admin list helpers and the commerce personal-data service. Nothing Inventory uses is registered by the *Commerce* (store) feature: it only adds the store setup guide, `CommercePermissionProvider` and the staff roles step. `InventoryPermissionsProvider` grants to the staff role names as stereotypes (strings in `CrestApps.OrchardCore.Abstractions`), which works without the roles existing. |
| `CrestApps.OrchardCore.Core` | Direct project reference of the Inventory module | Shared library already used by every catalog module; it only arrived transitively before. |
| `Commerce.Api.Core` | Keep the reference; the endpoints already live in the separate *Inventory API* feature (`[Feature(InventoryConstants.Features.Api)]`) | `ProjectReferenceRulesTests` lists it as a neutral contract any building block may use. There is no Commerce API feature to require: `MapCommerceApi` is a route-group helper over `MapModuleApi`. |
| `Commerce.Core`, `Commerce.Abstractions` (e-mail sender) | Keep the reference; used only by the *Back-in-Stock Alerts* feature, which is a storefront feature (shoppers) | Neutral by the same test (e-mail templates, store profile and places). |
| `Customers.Abstractions` (personal data contributor) | Keep the reference; used only by *Back-in-Stock Alerts* | An `.Abstractions` project; its service is registered by Commerce Foundation, which Inventory now depends on. |
| `OrderConstants.Features.Orders` | Already a `[RequireFeatures]` startup (`OrdersStartup`). If WP12 drops `Orders.Core`, the ID moves to an `OrdersConstants` in a new `CrestApps.OrchardCore.Orders.Abstractions` (owner's `.Abstractions`) | Feature IDs come from constants (`FeatureIdLiteralRatchetTests`). |
| `InventoryOrderEventHandler` + `ExpiredStockHoldsBackgroundTask` | Already in `OrdersStartup` (`[RequireFeatures(Orders)]`) | Reservations on order events are order integration. |
| `IFulfillmentLocationProvider` registration | Move from the main `Startup` into `OrdersStartup`, through a small adapter class (`InventoryFulfillmentLocationProvider`) so `InventoryLocationService` no longer implements an Orders interface | Only Orders (returns) and Shipping consume it, and Shipping depends on Orders. |
| Cart holds in `InventoryAvailabilityProvider` | Move the `IOrderStore` lookup behind a small Inventory-owned seam (for example `ICartHoldSource` in `Inventory.Core`, empty by default) with the Orders implementation registered in `OrdersStartup` | Today it is runtime-optional (`GetService`) but compile-time coupled. |

With these moves every use of `Orders.Core` types sits in code registered only by `OrdersStartup`, so the *Inventory*
feature never needs the Orders feature, the storefront, carts or checkout to be enabled. The project reference to
`Orders.Core` can stay (a module may reference a `.Core` library; a reference does not enable a feature), or be replaced
by an `Orders.Abstractions` project if the package graph must shrink. Moving `Order` and the event contexts into an
`Orders.Abstractions` is large (`Order` carries lines, discounts, tenders, tax lines, addresses and quotes) and is not
needed for D-23's outcome, so this report recommends keeping the `Orders.Core` reference.

## Finding outside the Inventory module: Products depends on the store feature

`src/Modules/CrestApps.OrchardCore.Products/Manifest.cs` makes the *Products* feature depend on
`CommerceConstants.Features.Area`. Inventory depends on Products, so even after the change above, enabling Inventory
still enables the *Commerce* (store) feature through Products. D-23's acceptance criterion (Inventory on a tenant without
the storefront Commerce feature) therefore also needs Products to depend on `CommerceConstants.Features.Foundation`.
Reading the Products module: it registers an `IStoreSetupStep` (inert when the store setup guide is off) and grants to
staff role names as stereotypes; nothing found uses a service the store feature registers. This was not compiled or run
in the spike (a manifest constant change compiles either way); WP12-T01 verifies it on a fresh tenant.

## Verdict on D-23

**Yes**, with two amendments:

1. Inventory's feature dependency moves to Commerce Foundation and all order integration sits in `OrdersStartup`
   (`[RequireFeatures(Orders)]`), as D-23 says, but the project references to `Commerce.Core`, `Commerce.Api.Core` and
   `Customers.Abstractions` stay (they are neutral building blocks under `ProjectReferenceRulesTests`), and the
   reference to `Orders.Core` stays unless an `Orders.Abstractions` is created later. Dropping the references is not
   what keeps the store off; the manifest dependencies are.
2. Products' feature dependency also moves from the Commerce feature to Commerce Foundation, or Inventory still turns
   the store feature on.

## Steps for WP12-T01

1. Inventory `Manifest.cs`: replace `CommerceConstants.Features.Area` with `CommerceConstants.Features.Foundation` in the
   *Inventory* feature.
2. Products `Manifest.cs`: replace `CommerceConstants.Features.Area` with `CommerceConstants.Features.Foundation` in the
   *Products* feature. Check the Products setup step and permission stereotypes still behave when the store feature is
   off, and that a store tenant (which enables the store feature through Carts, Checkout and Orders) is unchanged.
3. Inventory `.csproj`: add a direct reference to `src/Core/CrestApps.OrchardCore.Core`; keep `Commerce.Core`,
   `Commerce.Api.Core`, `Customers.Abstractions` and `Orders.Core`.
4. Add `InventoryFulfillmentLocationProvider : IFulfillmentLocationProvider` (delegating to `IInventoryLocationService`),
   drop the interface from `InventoryLocationService`, and register the adapter in `OrdersStartup` instead of the main
   `Startup`.
5. Add an Inventory-owned cart-hold seam in `Inventory.Core` (default: no holds), move the `IOrderStore` lookup of
   `InventoryAvailabilityProvider` into an Orders implementation registered in `OrdersStartup`.
6. Add a guard test (in `tests/CrestApps.OrchardCore.Tests/Architecture` or the PSA guards) that no type in the
   Inventory assembly outside the classes registered by `OrdersStartup` references a type from the `Orders.Core`
   assembly, and that the *Inventory* and *Products* manifests do not depend on `CommerceConstants.Features.Area`.
7. Integration test (PSA integration project): a fresh tenant with Inventory and Purchase Orders enabled and neither the
   Commerce, Orders, Carts nor Checkout feature; receive stock through a purchase order; Inventory admin pages load.
   And a store tenant: an order still reserves, sells and releases stock (existing Inventory tests unchanged).
8. Update the Inventory module README and the Technical Manual page to say Inventory needs Products and Commerce
   Foundation, and that order reservations, the fulfillment location provider and cart holds come with the Orders
   feature.
