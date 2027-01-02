---
sidebar_label: Assets
title: Assets and Fleet
description: "Equipment, vehicles and tools installed at customers, with types, meters, hierarchy and warranty, and Fleet booking and van stock."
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
| Asset Relationships | `CrestApps.OrchardCore.Assets.Relationships` | Assets |
| Software Licenses | `CrestApps.OrchardCore.Assets.Software` | Assets |
| Asset Discovery | `CrestApps.OrchardCore.Assets.Discovery` | Assets |

## Records

All live in the `Assets` YesSql collection.

- **`AssetType`**: `Name`, `Category` (`Equipment`, `Vehicle`, `Tool`, `CustomerUnit`, `Component`, `Facility`), `Description`, `Attributes` (`AssetAttributeDefinition`: `Name`, `Kind` Text, Number, Date or YesNo) and `Meters` (`MeterDefinition`: `Name`, `Unit`, `Cumulative`, true by default). Two attributes or meters can't share a name. The editor adds and removes attributes and meters with **Add attribute**, **Add meter** and the trash button (the shared `crestapps-repeater`, so the feature depends on CrestApps Resources).
- **`Asset`**: `Number` (the next `A-00042` when left empty, unique), `Name`, `AssetTypeId`, `ProductId`, `SerialNumber`, `Manufacturer`, `Model`, `OwnerKind` (`Internal`, `Customer`, `Account`, `Contact`) and `OwnerId` (required unless internal), `Location` (an `Address`, with coordinates once geocoded; a changed address loses its old ones), `ParentAssetId` (the hierarchy; an asset can't be inside itself, directly or further up), `Status` (`Active`, `InService`, `OutOfService`, `Retired`), `InstallDate`, `Warranty` (`StartDate`, `EndDate`, `Provider`, `Terms`; `Covers(date)`), `Attributes` (values of its type's attributes, by name), `Documents` (media paths, picked with Orchard Core's media picker when Media is on, typed one a line otherwise) and `Fleet`. The editor enters `Location` with the Addresses building block's editor (`IAddressEditorService`), so the feature depends on Addresses.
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

## Configuration items

Assets are the configuration items (CIs) the service desk, changes and agreements rely on.

- **Life cycle.** `Asset.LifecycleState` (`Ordered`, `InStock`, `Deployed`, `InRepair`, `Retired`, `Disposed`, or none) sits beside `Status` and is edited in the editor's **Life cycle** card. `AssetIndex` keeps it, with the warranty's last day as a number (`WarrantyEndDay`, such as 20261120).
- **External keys.** `Asset.ExternalKeys` (`AssetExternalKey`: `Source`, `Key`) are the keys other systems know the asset by. Each source and key names one asset of the tenant: `AssetHandler` refuses a second one, and `AssetExternalKeyIndex` (one row per key) finds it (`AssetStore.FindByExternalKeyAsync(source, key)`).
- **Manual fields.** `Asset.ManualFields` lists the fields a person set by hand (`AssetFields`: `Name`, `SerialNumber`, `Manufacturer`, `Model`, `Status`, `LifecycleState`, `Owner`, and `Attribute:` plus an attribute's name). When a person saves an asset that has external keys, the fields they changed are added (`AssetFields.MarkChanged`); the **Life cycle** card lists them so one can be cleared and written by discovery again.
- **Relationships** (Asset Relationships feature). Record links ([typed record links](./resources.md)) between two assets with the kinds of `AssetLinkKinds`: `DependsOn`/`DependedOnBy`, `RunsOn`/`Hosts`, `ConnectedTo` (the same both ways), `InstalledOn`/`HasInstalled`, `Contains`/`ContainedIn` and `BackedUpBy`/`BacksUp`. The **Relationships** card of the asset's page lists them, links another asset (`assets/view/{id}/relationships/link`, Manage assets, and View assets on both through the record link service) and removes one.
- **Impact.** `IAssetImpactService.GetImpactAsync(assetId, maxDepth)` walks the relationships breadth first and lists the assets a failure reaches: those that depend on it, run on it, are installed on it or sit inside it, then theirs, at most 10 relationships deep (`AssetsConstants.MaxImpactDepth`) and 500 assets; each asset once, at the depth first reached, never the asset itself. Connections and backups don't carry a failure. The **Relationships** card shows the first 25.
- **Linked assets can't be deleted.** `AssetRecordLinkUsage`, an `IAssetUsage` of the Assets feature, reports any record link to the asset: a relationship, a ticket it affects, a change, an agreement. The asset is retired instead.

## Software licenses

The Software Licenses feature keeps `SoftwareLicense` records in the `Assets` collection: `Number` (the next `SL-00042` when empty), `Product`, `Version`, `Publisher`, `Reference` (the order or contract, never the license key), `Seats` (0 for no limit), `ExpiresOn`, `AccountId`, `AssetIds` and `Notes`. A license can't be installed on more assets than its seats, nor on an asset that doesn't exist. `SoftwareLicenseIndex` (number, product, account, last day) and `SoftwareLicenseAssetIndex` (one row per asset) back the list under **Assets** → **Software licenses** (`assets/software-licenses`, View assets; Manage assets to change), the **Software licenses** card of an asset's page, and `SoftwareLicenseAssetUsage`, which keeps an asset a license is installed on from being deleted.

## Expiry follow-ups

With [Follow-ups](./follow-ups.md) on, a warranty or a software license that ends soon is a follow-up of the asset or the license. Without Follow-ups, nobody is told.

| Kind | Follows | Tells |
| --- | --- | --- |
| **Asset warranty ending** (`AssetWarrantyEnding`) | `Asset.Warranty.EndDate` of an asset in use | The administrators and the users of the roles that grant Manage assets, one notice each |
| **Software license expiring** (`SoftwareLicenseExpiring`, Software Licenses feature) | `SoftwareLicense.ExpiresOn` | The same people |

- **When.** The steps of a follow-up come after its start, so the days are counted from 90 days before the last day, at midnight in the site's time zone. The default schedule has one step at 60 days: 30 days before the last day. Under **Settings** → **Follow-ups**, 76 tells people 14 days before, 90 on the last day itself, and several days tell them several times. A date entered later than its step is told at the next open send window.
- **Scheduled on save.** A handler of the asset and license catalogs schedules the follow-up, so the editor, recipes, imports, discovery and AI tools all count. Only a changed last day schedules it again. Clearing the day, moving it to the past, retiring or disposing of the asset, or deleting the record cancels it. A day already past schedules nothing.
- **Checked when it is sent.** The handler reads the record again and stops when the last day is another one, the asset is no longer in use, or the record is gone.
- **Records from before.** The first time Follow-ups is on together with the feature, a background step reads the records already there, 200 a run, and schedules theirs. It runs once: a last day changed while Follow-ups or the kind is off gets its follow-up the next time the record is saved with it on.

The list of licenses marks a license that ends within 30 days (`AssetsConstants.ExpiringSoonDays`), whatever the follow-up's schedule is. With Workflows on too, each step that goes out starts **Asset Warranty Expiring** or **Software License Expiring**.

## Discovery

The Asset Discovery feature keeps assets up to date from other systems. A module registers an `IAssetDiscoverySource` (`Name`, `DisplayName`, `DiscoverAsync`) with `services.AddAssetDiscoverySource<TSource>()`; the **Asset discovery** background task asks each source hourly and calls `IAssetDiscoveryService.UpsertAsync(source, device)` for each `DiscoveredAsset` (`Key`, `AssetTypeId`, `Name`, `SerialNumber`, `Manufacturer`, `Model`, `OwnerKind`/`OwnerId`, `Status`, `LifecycleState`, `Attributes`):

- The device is matched by the source's name and its key, under a lock on the key, so two runs create it once. With no asset of that key, a device with a serial number is matched to the one asset of its owner, or of no customer (`Internal`), with that serial number, whose maker agrees and that has no key from the source (an asset delivered before its monitoring agent was installed, such as a serialized unit Inventory delivered on a requisition, an order or a work order), and that asset gets the key: the device is not made a second asset and counted twice. Inventory's delivery does the same the other way round: a unit delivered with the serial number of a device already reported takes that asset. Two or more such assets match none. Makers agree when either is left out or the words of the shorter name start the longer one, in any case (`Dell` and `DELL Inc.`). Another customer's asset is never matched by serial number, and neither is any customer's asset for a device reported without an owner, such as one of an RMM organization nobody mapped yet: the device becomes an asset of its own. A new device needs an asset type; it gets the key as its external key.
- A value left `null` is not reported. A field in `ManualFields` is never written.
- An asset whose values already match is not saved: a second upsert of the same device returns `Unchanged`.

No source ships with the feature; remote monitoring connectors add theirs.

## Agreement quantities

With Agreements on, an agreement's recurring line can take its quantity from **Assets of the account** (`IAdditionQuantitySource` kind `AccountAssets`): the number of assets the agreement's account owns, of the asset types ticked **Count on agreements**, that are in use (state Active) and deployed when they track their life cycle. It is read on the billing day.

## Inventory changes

- Stock locations moved from the Inventory settings to a `StockLocation` store (`ItemId` is the location id, `Name`, `Address`, `Position`, `OwnerKind`, `OwnerId`). A migration step moves the locations kept in the settings into it once it has run, keeping their ids and their order, so stock levels and movements still point at them; until then `InventoryLocationService` also reads the settings. The settings page edits the site's own locations in the store; locations owned by other records are managed with their owner.
- `StockMovement` gains `ReferenceType` and `ReferenceId` (indexed) beside `OrderId`, and the `Consumed` kind.
- `IInventoryService.ConsumeAsync(stockItemId, locationId, quantity, referenceType, referenceId, reason, actor)` uses units up at a location, refusing more than it has available, and records what they were for.

## Extending

- `DisplayDriver<Asset>`: adds a section to the asset editor (`assets/edit/{id?}`), which is built with `IDisplayManager<Asset>`. The built-in fields are one driver, `AssetFields_Edit` at `Content:1`. Register yours with `services.AddDisplayDriver<Asset, TDriver>()`, bind your own view model with the driver's `Prefix`, and report errors under it (`$"{Prefix}.Field"`). The asset's own rules (`AssetManager.ValidateAsync`) run after every section and are reported under the `Asset` prefix. When anything fails the asset isn't saved and the editor cancels the session, so records a section wrote are not kept either.
- `DisplayDriver<Asset>` for the `DetailAdmin` display type: adds a card to the asset's page (`assets/view/{id}`), under its own cards. The page builds it with `IDisplayManager<Asset>.BuildDisplayAsync(asset, updater, "DetailAdmin")`; the built-in drivers show nothing there.
- `DisplayDriver<AssetRow>`: adds to a row of the asset list (zones `Content`, `Tags` and `Actions`; grid columns `Name` and `Details`).
- `IAssetUsage`: keeps an asset your records point to from being deleted (see above).
- `IAssetImpactService`: what a failure of an asset impacts (see [Configuration items](#configuration-items)).
- `IAssetDiscoverySource` and `IAssetDiscoveryService`: keep assets up to date from another system (see [Discovery](#discovery)).
- `IFollowUpObserver`: hear about the follow-ups of warranties and licenses that end soon (see [Expiry follow-ups](#expiry-follow-ups) and [Follow-ups](./follow-ups.md)).

## Workflows and data source

With Software Licenses and Workflows on: the events **Software License Created**, **Software License Updated**, **Software License Deleted**, **Software License Expiring** (input `LicenseId`, `Number`, `Product`, `AccountId`, `Seats`, `AssetIds`, `ExpiresOn`) and **Asset Warranty Expiring** (`AssetId`, `Number`, `Name`, `EndDate`), the last two when [Follow-ups](./follow-ups.md) is on, and the task **Assign Software License** (license id, asset id, remove; outcomes `Done`, `NotFound`, `Refused` when the seats are used).

With Data Pipelines on, the **Assets** data source has the **Asset register** data set (number, name, type, owner, state, life cycle state, warranty end) and, with Software Licenses on, **Software licenses** (product, seats, seats used, expiry, account). Both need View assets.

## Recipes and deployment

<YouTube video="field-service-administration" title="Video of copying the asset setup with a deployment plan" start={298} end={359} />

The `Assets` recipe step creates or updates asset types (`Types`) and assets (`Assets`, parents first) by `ItemId`, with the editor's checks. The **Asset types and assets** deployment step exports the types, and the assets unless told not to. Meter readings stay where they were taken. An asset's `LifecycleState`, `ExternalKeys`, `ManualFields` and a type's `CountsOnAgreements` travel with them; relationships are record links, exported by the **Record links** step.

The `SoftwareLicenses` recipe step creates or updates licenses (`Licenses`) by `ItemId`, with the editor's checks; import the assets they are installed on first. The **Software licenses** deployment step exports every license.

## Bulk import

With Content Transfer on, the **Assets** import target (`Assets.Asset`) loads assets from a CSV or Excel file, matched by an `ExternalKeys` entry with the source `Import`, so a corrected file updates the assets it already created. See the [Professional services migration toolkit](./professional-services-migration.md) for its columns.

## Permissions

<YouTube video="field-service-administration" title="Video of the field service permissions" start={197} end={256} />

| Permission | Allows |
| --- | --- |
| `ManageAssets` (Manage assets) | Asset types, assets and meter readings; relationships and software licenses. |
| `ViewAssets` (View assets) | The asset list and pages. Implied by Manage assets. |
