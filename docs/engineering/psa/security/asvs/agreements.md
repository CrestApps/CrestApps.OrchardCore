# ASVS 5.0 L2: Agreements and entitlements

WP16-T02. Module: `CrestApps.OrchardCore.Agreements`. Threat model: [agreements and entitlements](../threat-model-agreements-and-entitlements.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-1.2.1` Output encoding | Platform | [platform.md](platform.md#v1-encoding-and-sanitization) |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Agreements.AgreementTypesTests.UnknownKind_Refused`, `CrestApps.OrchardCore.Tests.Agreements.AgreementEditorRulesTests.AnAgreementThatCoversNoHours_KeepsNone_AndOnlyADraftCanBeDeleted` |
| `v5.0.0-2.3.1` Steps in order (lifecycle) | Proven | `CrestApps.OrchardCore.Tests.Agreements.AgreementLifecycleCommandsTests.TheStateMachine_AllowsOnlyThePlannedMoves` |
| `v5.0.0-2.3.2` Limits enforced (warnings and expiry once) | Proven | `CrestApps.OrchardCore.Tests.Agreements.AgreementsTests.TheLifecycle_WarnsAt80And100PercentOnce_TellsOfTheEndOnce_AndExpiresPastTheEnd`, `CrestApps.OrchardCore.Tests.Agreements.AgreementLifecycleCommandsTests.TopUp_OncePerThresholdAndPeriod` |
| `v5.0.0-2.3.3` All or nothing, once (billing runs) | Proven | `CrestApps.OrchardCore.Tests.Agreements.AgreementBillingOverageTests.Overage_ItemOnce`, `CrestApps.OrchardCore.Psa.IntegrationTests.AgreementBillingTests.RunTwice_InvoicesOnce`, `CrestApps.OrchardCore.Psa.IntegrationTests.AgreementMigrationTests.EntitlementsStep_RunTwice_WritesEachOnce_ReportMatches` |
| `v5.0.0-2.2.3` Related data consistent (ticket's agreement is the ticket's account's) | Proven | `CrestApps.OrchardCore.Tests.Tickets.TicketAgreementTests.AnAgent_ChangesOrClearsTheAgreement_OnTheTimeline_AndAnotherAccountsIsRefused`, `CrestApps.OrchardCore.Tests.Tickets.TicketAgreementUsageTests.ChangingATicketsAgreement_LeavesItsPastTimeOnTheOldAgreement` |
| `v5.0.0-8.2.1` Function-level access | Proven for the pages; the AI tool and record kind: By design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): access is decided by who may use the AI profile, agent or MCP server; the tools check no permission | `CrestApps.OrchardCore.Tests.Agreements.AI.GetAgreementBalanceToolTests.ACallerWhoIsNotSignedIn_OrHoldsNoPermissions_GetsTheBalance`, `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementRecordKindTests.Agreements_AreAReadOnlyKind_ReadWithViewAgreements_OnTheAgreementsFeature` |
| `v5.0.0-8.2.2` Data-level access | Proven: the portal, and staff limited to the accounts they look after (`ViewAccountAgreements`, gap G5) on the list, the account tab and the register, amendments, balances and recurring lines data sets | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `PortalAgreementsProbe`, `AccountAgreementsTabProbe`, `AgreementsAdminListProbe` and the agreement data sets), `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.AccountScopedDataSet_DoesNotCountAnotherAccountsRecordsInTheDatabase`, `CrestApps.OrchardCore.Tests.Agreements.AgreementAccessServiceTests.AgreementScope_IsEveryAccount_MyAccounts_OrNothing` |
| `v5.0.0-8.2.3` Field-level access | Proven: allow-listed fields; the AI tool names every account (By design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): access is decided by who may use the AI profile, agent or MCP server; the tools check no permission) | `CrestApps.OrchardCore.Tests.Agreements.AI.GetAgreementBalanceToolTests.AnAccountsName_IsGivenOnlyForAnAccount`, `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementRecordKindTests.TheProjection_GivesTheAllowListedFields_AndNamesOtherFeaturesTermsWithoutTheirValues` |
| `v5.0.0-15.3.1` Only the needed fields returned | Proven | `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementRecordKindTests.TheProjection_GivesTheAllowListedFields_AndNamesOtherFeaturesTermsWithoutTheirValues` |
| `v5.0.0-5.x` File handling | N/A: agreements store no files of their own | — |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Agreement changes in the Audit Trail | Proven: added, changed, removed, every status change, renewal, amendment and top-up, as the user who made it (gap G6) | `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.Agreements_RecordAddChangeRemoveAndStatus_AsTheSignedInUser` |

## Unproven

None.
