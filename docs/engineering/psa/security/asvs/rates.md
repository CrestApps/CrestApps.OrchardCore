# ASVS 5.0 L2: Rates

WP16-T02. Module: `CrestApps.OrchardCore.Rates` (work roles, rate cards, the rate resolver). Threat model: [billing and accounting](../threat-model-billing-and-accounting.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Line_UnknownStage_Refused`, `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Line_MultiplierWithoutStage_Refused`, `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Line_SameRoleAndStageTwice_Refused`, `CrestApps.OrchardCore.Tests.Rates.RatesIntegrationPointsTests.StaffDefaultRole_UnknownRole_Refused` |
| `v5.0.0-2.2.3` Related data consistent (no overlapping active cards) | Proven | `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Activate_OverlappingSameScopeAndCurrency_Refused` |
| `v5.0.0-2.3.1` Steps in order (retired cards stay retired; active cards are not edited by import) | Proven | `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Activate_Retired_Refused`, `CrestApps.OrchardCore.Tests.Rates.RatesIntegrationPointsTests.Import_IntoActiveCard_Refused` |
| `v5.0.0-2.3.3` Imports are repeatable | Proven | `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.RateCards_RecipeWithCodes_ImportsLinesByIdAndRunsTwiceWithoutDuplicates`, `CrestApps.OrchardCore.Tests.Rates.WorkRolesTests.WorkRoles_ExportThenImport_GiveIdenticalRoles_WithoutDuplicatesOnASecondRun` |
| `v5.0.0-2.2.3` Referential integrity (roles in use are not deleted) | Proven | `CrestApps.OrchardCore.Tests.Rates.WorkRolesTests.Delete_InUse_Refused`, `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Delete_UsedWorkRole_RefusedByTheCard` |
| `v5.0.0-8.2.3` Field-level access (cost rates) | Proven | `CrestApps.OrchardCore.Tests.Rates.RateResolverTests.Api_WithoutViewCostRates_OmitsCost`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.RoleTemplates_CostRatesOnlyForFinanceRoles` |
| `v5.0.0-8.2.1` Function-level access | Platform pattern: every admin action checks a Rates permission | Unproven by a controller test, see below |
| `v5.0.0-5.x`, `v5.0.0-4.x` | N/A: no uploads and no public API beyond the rate resolver | — |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Work roles and rate cards in the Audit Trail | Proven: added, changed (activation and retirement are changes) and removed, with the rates (gap G10) | `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.WorkRolesAndRateCards_RecordAddChangeAndRemove_WithTheRates` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-8.2.1` admin actions refuse users without Manage Rates | A controller test per action group, like `PurchaseOrdersAdminControllerTests.Delete_WithoutManageInventory_IsForbidden_AndDeletesNothing` |
