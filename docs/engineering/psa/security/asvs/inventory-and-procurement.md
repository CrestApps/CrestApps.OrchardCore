# ASVS 5.0 L2: Inventory, procurement and Assets

WP16-T02. Modules: `CrestApps.OrchardCore.Inventory` (stock, locations, purchase requisitions and orders, tracked units, AI tools, data sets), `CrestApps.OrchardCore.Assets`. Threat model: [procurement and inventory](../threat-model-procurement-and-inventory.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Inventory.InventoryStockTests.ANegativeCount_AndAMissingItem_AreRefused`, `CrestApps.OrchardCore.Tests.Inventory.InventoryStockTests.AnAdjustmentThatChangesNothingOrIsNotAnAdjustment_IsRefused`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderSupplierTests.PurchaseOrder_AccountThatIsNotASupplier_IsRefused`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrdersAdminControllerTests.CreatePost_WithoutASupplier_ShowsTheFormAgain_AndSavesNothing` |
| `v5.0.0-2.3.1` Steps in order (purchase-order lines and costs) | Proven | `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyLinesAsync_Draft_ChangesRemovesAndRefusesLines`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyLinesAsync_Ordered_ChangesOnlyTheCosts`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderRulesTests.ApplyDetails_Location_ChangesOnlyToAListedOne_UntilStockArrived` |
| `v5.0.0-2.3.2` Limits (licence seats, available units) | Proven | `CrestApps.OrchardCore.Tests.Assets.AssetLifecycleTests.License_RefusesMoreAssetsThanSeats`, `CrestApps.OrchardCore.Tests.Inventory.InventoryLocationTests.ATransfer_MovesOnlyAvailableUnits_AndKeepsTheTotal` |
| `v5.0.0-2.3.4` Limited resources under concurrency | Proven | `CrestApps.OrchardCore.Tests.Inventory.InventoryStockTests.TwoCheckoutsHoldingTheLastUnitAtTheSameMoment_OnlyTheFirstToCommitKeepsIt`, `CrestApps.OrchardCore.Tests.Inventory.AI.InventoryToolTests.AStockChangeThatLosesARace_IsBusy_AndLaterChangesInTheMessageAreRefused` |
| `v5.0.0-2.3.3` Once (requisitions to orders) | Proven | `CrestApps.OrchardCore.Tests.Inventory.PurchaseRequisitionTests.Requisitions_AggregateIntoPurchaseOrders_BySupplier_Once` |
| `v5.0.0-8.2.1` Function-level access | Proven | `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrdersAdminControllerTests.Delete_WithoutManageInventory_IsForbidden_AndDeletesNothing`. The AI tools: By design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): access is decided by who may use the AI profile, agent or MCP server; the tools check no permission; a purchase order is still ordered through the approval policy (`CrestApps.OrchardCore.Tests.Inventory.AI.InventoryToolTests.Tool_ChecksNoPermission_ForACallerWhoIsNotSignedIn`, `CrestApps.OrchardCore.Tests.Inventory.AI.PurchaseOrderToolTests.Tool_ChecksNoPermission_ForACallerWhoIsNotSignedIn`, `CrestApps.OrchardCore.Tests.Assets.AssetAIToolTests.Tool_RunsForACallerWithoutThePermission`) |
| `v5.0.0-8.2.2` Data-level access (requisitions, data sets) | Proven | `CrestApps.OrchardCore.Tests.Inventory.PurchaseRequisitionTests.Requester_SeesOnlyTheirOwnRequisitions`, `CrestApps.OrchardCore.Tests.Inventory.InventoryReportDataSourceTests.WithoutViewInventory_NothingIsExposed`, `CrestApps.OrchardCore.Tests.Inventory.InventoryReportDataSourceTests.WithoutAUser_NothingIsExposed` |
| `v5.0.0-1.2.10` *(L3, met)* CSV formula injection | Proven | `CrestApps.OrchardCore.Tests.Regression.CsvFormulaInjectionTests.StockCsv_GuardsATitleThatStartsLikeAFormula_AndStillReadsTheCounts` |
| `v5.0.0-15.2.3` Only the needed functionality (no storefront on a PSA tenant) | Proven | `CrestApps.OrchardCore.Psa.IntegrationTests.InventoryWithoutStorefrontTests.PsaTenant_WithInventory_HasNoStorefront` |
| `v5.0.0-5.x` CSV import | Partly proven | `CrestApps.OrchardCore.Tests.Inventory.InventoryStockLevelTests.Csv_RoundTripsCounts_FindingColumnsByName_AndQuotedValues` |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Purchase requisitions and orders in the Audit Trail | Proven: added, changed, removed and every status change of both (gap G6); stock movements keep their own ledger with actor and reason | `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.PurchaseRequisitionsAndOrders_RecordAddChangeRemove_AndAStatusChangeAsItsOwnEvent`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderStoreObserverTests.AddingSavingAndRemovingAnOrder_TellsTheObservers_WithTheStatusItHadWhenRead` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-5.2.1` size of a stock count CSV import | Cap the import size and test it |
