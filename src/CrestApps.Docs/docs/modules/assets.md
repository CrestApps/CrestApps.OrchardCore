---
sidebar_label: Assets
title: Assets and Fleet
description: "Equipment, vehicles, tools and units installed at customers: types with attributes and meters, a hierarchy, warranty and meter readings; and Fleet, which books vehicles and equipment on their own calendars and keeps van stock."
user_manual:
  - user-manual/field-service/assets
---

The **Assets** module (`CrestApps.OrchardCore.Assets`, with `Assets.Abstractions` and `Assets.Core`) keeps the things a business services or uses: its own vehicles, equipment and tools, and the units installed at its customers. It references no vertical, so field service, CRM and others build on it.

The admin screens are described in the User Manual: [Assets](../user-manual/field-service/assets.md).

<YouTube video="field-service-assets" title="Narrated video of adding an asset type, an asset, its owner and a meter reading" />

## Features

| Feature | Id | Depends on |
| --- | --- | --- |
| Assets | `CrestApps.OrchardCore.Assets` | — |
| Fleet | `CrestApps.OrchardCore.Assets.Fleet` | Assets, Calendars Resources |

## Records

All live in the `Assets` YesSql collection.

- **`AssetType`**: `Name`, `Category` (`Equipment`, `Vehicle`, `Tool`, `CustomerUnit`, `Component`, `Facility`), `Description`, `Attributes` (`AssetAttributeDefinition`: `Name`, `Kind` Text, Number, Date or YesNo) and `Meters` (`MeterDefinition`: `Name`, `Unit`, `Cumulative`, true by default). Two attributes or meters can't share a name.
- **`Asset`**: `Number` (the next `A-00042` when left empty, unique), `Name`, `AssetTypeId`, `ProductId`, `SerialNumber`, `Manufacturer`, `Model`, `OwnerKind` (`Internal`, `Customer`, `Account`, `Contact`) and `OwnerId` (required unless internal), `Location` (an `Address`, with coordinates once geocoded; a changed address loses its old ones), `ParentAssetId` (the hierarchy; an asset can't be inside itself, directly or further up), `Status` (`Active`, `InService`, `OutOfService`, `Retired`), `InstallDate`, `Warranty` (`StartDate`, `EndDate`, `Provider`, `Terms`; `Covers(date)`), `Attributes` (values of its type's attributes, by name), `Documents` (media paths) and `Fleet`.
- **`AssetMeterReading`** (only ever added): `AssetId`, `Meter`, `Value`, `Utc`, `Source` (`Manual`, `WorkOrder`, `Api`), `SourceId`, `RecordedBy`.

`AssetStore.ListByCategoryAsync(category, statuses)` lists the assets whose type is of a category, such as every vehicle, by name; the asset list filters the same way with `category` (for example `assets?category=Vehicle`).

**Assets in use.** A module whose records point to assets registers an `IAssetUsage` with `services.AddAssetUsage<TUsage>()`: `GetUsageAsync(asset)` returns why the asset is in use, such as "Its purchase is posted to the ledger.", or `null`. `AssetStore` refuses to delete an asset in use (an `InvalidOperationException` with the reasons), so no path deletes it; the admin page says why and suggests setting its state to **Retired** instead. `AssetStore.GetUsageReasonsAsync` returns the reasons.

`AssetService.RecordReadingAsync` refuses a meter the asset's type doesn't have, and a reading of a cumulative meter lower than the last one before it. `ReadingsAsync`, `ChildrenAsync` and `AncestorsAsync` read an asset's history and hierarchy.

## Owners

An asset is owned by the business, or by a customer, an account (of the Accounts module) or a CRM contact, picked in the editor by name. Each kind of owner is read from the shared [parties](./parties.md): an `IPartySource` (`Kind`, `SearchAsync`, `GetNamesAsync`) of the party kind the owner kind maps to (`AssetOwners.ToPartyKind`), and only the kinds with a source can be chosen. The stored `OwnerKind` and `OwnerId` are unchanged; `asset.ToParty()` reads them as a `PartyRef`:

| Owner kind | Party kind and source | Comes with |
| --- | --- | --- |
| Customer | `User` (the owner id is a user id): `UserPartySource`, by user name or email | `OrchardCore.Users` (registered by Assets) or the CrestApps Users module |
| Account | `Account`: `AccountPartySource`, the account types of `IAccountContentTypeProvider`, by display text; the editor's picker uses the Accounts search | Accounts (`CrestApps.OrchardCore.Accounts`) |
| Contact | `Contact`: content items with the Omnichannel Contact part, by display text (registered by Assets) | Omnichannel Management |

`AssetOwnerDirectory` names owners for the list, the asset's page and the editor; an owner it can't find shows its id. The editor's pickers search `Admin/api/crestapps/assets/owners/search?kind=&query=` (View assets), which returns up to 50 `{ value, text }` items. The asset list filters by owner with `ownerKind` and `ownerId`, and its **Add asset** keeps that owner.

With Omnichannel Management on, a CRM contact's page, and with Accounts on, an account's page, show an **Assets** card: the first ten assets it owns by name, **All** when there are more, and **Add an asset** for it.

## Fleet

`AssetFleet` keeps `Schedulable`, `CalendarId`, `Plate`, `Vin`, `Capacity`, `FuelType`, `HomeBase`, `DefaultDriverWorkerId`, `CarriesStock` and `StockLocationId`. The plate and VIN of a vehicle the business owns are edited in the editor's **Vehicle** card with or without Fleet (with Fleet on, also for equipment and tools); the rest is Fleet's, for vehicles, equipment and tools the business owns.

- **Booking.** A schedulable asset gets its own calendar of the Calendars **Equipment** type, which allows one booking at a time, so the calendar refuses a visit that overlaps another. `FleetCalendarHandler` creates it when the asset is saved, finds it again by source (`Asset`, the asset's id) and keeps its name.
- **Van stock.** With Inventory on, an asset that carries stock gets its own Inventory `StockLocation`, owned by the asset (`OwnerKind` `Asset`). Parts used on a job come off it with `IInventoryService.ConsumeAsync`. A van's location never fulfills orders.

## Inventory changes

- Stock locations moved from the Inventory settings to a `StockLocation` store (`ItemId` is the location id, `Name`, `Address`, `Position`, `OwnerKind`, `OwnerId`). A migration step moves the locations kept in the settings into it once it has run, keeping their ids and their order, so stock levels and movements still point at them; until then `InventoryLocationService` also reads the settings. The settings page edits the site's own locations in the store; locations owned by other records are managed with their owner.
- `StockMovement` gains `ReferenceType` and `ReferenceId` (indexed) beside `OrderId`, and the `Consumed` kind.
- `IInventoryService.ConsumeAsync(stockItemId, locationId, quantity, referenceType, referenceId, reason, actor)` uses units up at a location, refusing more than it has available, and records what they were for.

## Extending

- `DisplayDriver<Asset>`: adds a section to the asset editor (`assets/edit/{id?}`), which is built with `IDisplayManager<Asset>`. The built-in fields are one driver, `AssetFields_Edit` at `Content:1`. Register yours with `services.AddDisplayDriver<Asset, TDriver>()`, bind your own view model with the driver's `Prefix`, and report errors under it (`$"{Prefix}.Field"`). The asset's own rules (`AssetManager.ValidateAsync`) run after every section and are reported under the `Asset` prefix. When anything fails the asset isn't saved and the editor cancels the session, so records a section wrote are not kept either.
- `DisplayDriver<Asset>` for the `DetailAdmin` display type: adds a card to the asset's page (`assets/view/{id}`), under its own cards. The page builds it with `IDisplayManager<Asset>.BuildDisplayAsync(asset, updater, "DetailAdmin")`; the built-in drivers show nothing there.
- `DisplayDriver<AssetRow>`: adds to a row of the asset list (zones `Content`, `Tags` and `Actions`; grid columns `Name` and `Details`).
- `IAssetUsage`: keeps an asset your records point to from being deleted (see above).

## Recipes and deployment

<YouTube video="field-service-administration" title="Video of copying the asset setup with a deployment plan" start={298} end={359} />

The `Assets` recipe step creates or updates asset types (`Types`) and assets (`Assets`, parents first) by `ItemId`, with the editor's checks. The **Asset types and assets** deployment step exports the types, and the assets unless told not to. Meter readings stay where they were taken.

## AI tools

With the Orchard Core AI Agent feature on, the **Assets Agent** (`assets-agent`) and these tools, under **Field Service**, work for a signed-in person with the Assets permissions:

| Tool | Permission | Does |
| --- | --- | --- |
| `listAssets` | View assets | Assets by type, owner, status and a search on name, number or serial number. |
| `getAsset` | View assets | One asset with its warranty, hierarchy and latest readings; with `history`, its last 50 readings, newest first. |
| `recordAssetMeterReading` | Manage assets | Records a meter reading; a cumulative meter can't go down. |
| `saveAsset` | Manage assets | Creates or changes an asset with the editor's rules (`AssetEditorRules`): type, number, name, serial, maker, model, status, owner, parent, install date, place, warranty, attribute values, documents and, for the business's own vehicles and Fleet assets, plate, VIN, capacity, fuel, booking, stock and default driver. |
| `deleteAsset` | Manage assets | Deletes an asset with nothing inside it and nothing using it (`IAssetUsage`); otherwise says to set it Retired. Asks for approval. |
| `saveAssetType` | Manage assets | Creates or changes an asset type with its attributes and meters (`AssetTypeEditorRules`). |
| `deleteAssetType` | Manage assets | Deletes an asset type no asset uses. Asks for approval. |

Asset types are also the `assetType` record kind, which `listRecords` and `getRecord` read; `saveRecord` and `deleteRecord` send the model to `saveAssetType` and `deleteAssetType`, because the Asset Types editor posts rows of attributes and meters.

## Permissions

<YouTube video="field-service-administration" title="Video of the field service permissions" start={197} end={256} />

| Permission | Allows |
| --- | --- |
| `ManageAssets` (Manage assets) | Asset types, assets and meter readings. |
| `ViewAssets` (View assets) | The asset list and pages. Implied by Manage assets. |
