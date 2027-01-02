# Threat model: procurement and inventory

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Inventory without the storefront (`CrestApps.OrchardCore.Inventory`: stock items, locations, adjustments, transfers, counts, stock alerts, tracked units and serial numbers), procurement (purchase requisitions and purchase orders, suppliers as accounts), and Assets (`CrestApps.OrchardCore.Assets`: configuration items, relationships, software and licenses) as the receiving end of tracked units.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Inventory admin (items, locations, adjustments, counts) | Inventory staff with Manage Inventory | `src/Modules/CrestApps.OrchardCore.Inventory/Controllers/InventoryAdminController.cs` |
| Purchase requisitions | Any requester; buyers | `src/Modules/CrestApps.OrchardCore.Inventory/Controllers/PurchaseRequisitionsAdminController.cs` |
| Purchase orders | Buyers | `src/Modules/CrestApps.OrchardCore.Inventory/Controllers/PurchaseOrdersAdminController.cs` |
| Stock alerts, tracked units | Inventory staff | `StockAlertsController.cs`, `TrackedUnitsAdminController.cs` |
| Inventory and purchase-order AI tools | Staff with the tool's declared permission: each reading tool requires `ViewInventory`, each tool that changes stock, locations or purchase orders `ManageInventory` (see [`tool-access-rules.md`](../../ai/tool-access-rules.md)) | `src/Modules/CrestApps.OrchardCore.Inventory/AI/` (`InventoryAIToolBase.cs`, `InventoryToolScope.cs`) |
| Stock count CSV import and stock CSV export | Inventory staff | Inventory stock level services |
| Inventory data sets | Report readers with View Inventory | `src/Modules/CrestApps.OrchardCore.Inventory/DataSourcesStartup.cs` |
| Asset AI tools and editor | Staff | Assets module |

## Trust boundaries

1. Requester to buyer: a requester sees their own requisitions; a buyer turns them into purchase orders.
2. Staff to stock: changing stock needs Manage Inventory; reading needs View Inventory.
3. Files to the site: CSV imports come from people.
4. A PSA tenant has no storefront: inventory runs without products being for sale.

## Data stores

Stock items, levels, movements and reservations; stock locations; purchase requisitions and purchase orders (procurement catalogs); tracked units; assets and their relationships.

## Controls

| Control | Implemented in |
| --- | --- |
| Requisition access: own requisitions, buyers all | `src/Core/CrestApps.OrchardCore.Inventory.Core/Services/PurchaseRequisitionAccessService.cs` |
| Purchase-order rules: lines change only on a draft, costs only once ordered, location only to a listed one | Purchase-order services of the inventory core |
| Stock changes: optimistic concurrency, refused negative counts and empty adjustments | Inventory stock services |
| Inventory permissions | `src/Modules/CrestApps.OrchardCore.Inventory/InventoryPermissions.cs` |
| CSV formula guard on stock exports | Inventory CSV writer |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| INV-S1 | Spoofing | An AI tool call is made for a caller who is not signed in | Each tool declares `ViewInventory` or `ManageInventory` ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), which a visitor does not hold, so the call is refused before the tool runs; the approval policy still holds a purchase order | `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.EveryTool_SaysWhoMayCallIt`, `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.TheList_MatchesTheRegisteredTools` (pins each tool's permission), `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessPolicyTests.AToolThatNeedsAPermission_RunsForWhoeverHoldsIt_VisitorsIncluded` |
| INV-T1 | Tampering | A purchase order's lines or prices change after it was ordered | Lines change only on a draft; once ordered only costs change; the location only to a listed one until stock arrived | `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyLinesAsync_Draft_ChangesRemovesAndRefusesLines`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyLinesAsync_Ordered_ChangesOnlyTheCosts`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyDetails_Location_ChangesOnlyToAListedOne_UntilStockArrived` |
| INV-T2 | Tampering | A wrong or racing stock change corrupts counts | Wrong changes are refused; a change that loses a race is busy and later changes in the message are refused | `CrestApps.OrchardCore.Tests.Inventory.AI.InventoryToolTests.AdjustStock_RefusesAWrongChange_AndChangesNothing`, `CrestApps.OrchardCore.Tests.Inventory.AI.InventoryToolTests.AStockChangeThatLosesARace_IsBusy_AndLaterChangesInTheMessageAreRefused`, `CrestApps.OrchardCore.Tests.Inventory.InventoryStockTests.ANegativeCount_AndAMissingItem_AreRefused`, `CrestApps.OrchardCore.Tests.Inventory.InventoryStockTests.AnAdjustmentThatChangesNothingOrIsNotAnAdjustment_IsRefused` |
| INV-T3 | Tampering | A transfer moves units that are not available | Only available units move; the total is kept | `CrestApps.OrchardCore.Tests.Inventory.InventoryLocationTests.ATransfer_MovesOnlyAvailableUnits_AndKeepsTheTotal`, `CrestApps.OrchardCore.Tests.Inventory.AI.InventoryToolTests.TransferStock_MovesAvailableUnits_ToAListedLocationOnly` |
| INV-T4 | Tampering | A purchase order names an account that is not a supplier | Refused | `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderSupplierTests.PurchaseOrder_AccountThatIsNotASupplier_IsRefused` |
| INV-T5 | Tampering | Requisitions are aggregated into orders twice | Aggregation by supplier once | `CrestApps.OrchardCore.Tests.Inventory.PurchaseRequisitionTests.Requisitions_AggregateIntoPurchaseOrders_BySupplier_Once` |
| INV-T6 | Tampering | A stock CSV opened in a spreadsheet runs a formula | Cells that start like a formula are guarded | `CrestApps.OrchardCore.Tests.Regression.CsvFormulaInjectionTests.StockCsv_GuardsATitleThatStartsLikeAFormula_AndStillReadsTheCounts` |
| INV-T7 | Tampering | A license gets more assets than seats | Refused | `CrestApps.OrchardCore.Tests.Assets.AssetLifecycleTests.License_RefusesMoreAssetsThanSeats` |
| INV-R1 | Repudiation | Who adjusted stock or approved a purchase order is unknown | Stock movements record who and why; purchase requisitions and orders are Audit Trail events (added, changed, removed, each status change, as the user) | **Partly mitigated** (G6): `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.PurchaseRequisitionsAndOrders_RecordAddChangeRemove_AndAStatusChangeAsItsOwnEvent`; stock adjustments stay in the stock ledger only |
| INV-I1 | Information disclosure | A requester reads other people's requisitions | Requesters see only their own | `CrestApps.OrchardCore.Tests.Inventory.PurchaseRequisitionTests.Requester_SeesOnlyTheirOwnRequisitions` |
| INV-I2 | Information disclosure | Inventory data sets reach a user without View Inventory, or a run without a user | Nothing is exposed | `CrestApps.OrchardCore.Tests.Inventory.InventoryReportDataSourceTests.WithoutViewInventory_NothingIsExposed`, `CrestApps.OrchardCore.Tests.Inventory.InventoryReportDataSourceTests.WithoutAUser_NothingIsExposed` |
| INV-D1 | Denial of service | A PSA tenant with inventory exposes a storefront | Inventory runs without a storefront | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.InventoryWithoutStorefrontTests.ProfessionalServicesTenant_WithInventory_HasNoStorefront` |
| INV-E1 | Elevation of privilege | A user without Manage Inventory deletes a purchase order or changes stock | The pages: forbidden and nothing deleted. The AI tools: each one that deletes a purchase order or changes stock requires `ManageInventory`, and the asset meter reading tool `ManageAssets`, checked before the tool runs ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)) | `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrdersAdminControllerTests.Delete_WithoutManageInventory_IsForbidden_AndDeletesNothing`, `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.EveryTool_SaysWhoMayCallIt`, `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.TheList_MatchesTheRegisteredTools` (pins each tool's permission), `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessPolicyTests.AToolThatNeedsAPermission_RunsForWhoeverHoldsIt_VisitorsIncluded` |

## Gaps and follow-ups

- **INV-R1:** Audit Trail events for stock adjustments above a threshold.
- Procurement is not scoped by account (purchasing is internal); no account isolation probe is needed. Suppliers are accounts, so the account isolation of the portal does not apply to them.
