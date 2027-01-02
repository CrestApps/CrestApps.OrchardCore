# Threat model: agreements and entitlements

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Agreements (`CrestApps.OrchardCore.Agreements`, billed by Agreement Billing, `CrestApps.OrchardCore.Agreements.Invoicing`), entitlement balances (hours, incidents, retainers), agreement usage from tickets and time, the account agreements tab and the portal's My Agreements, the agreement AI tool and data sets, and the entitlement migration step.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Admin agreements list, editor, lifecycle commands (activate, renew, top up, end) | Staff with View, Manage or Renew Agreements | `src/Modules/CrestApps.OrchardCore.Agreements/Controllers/AgreementsController.cs`, `AgreementTypesController.cs` |
| Portal My Agreements | Portal users of the account | `src/Modules/CrestApps.OrchardCore.Agreements/Controllers/MyAgreementsController.cs`, `src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementPortalService.cs` |
| Ticket agreement picker | Agents | Ticket panel (Tickets module) |
| AI tool Get Agreement Balance, read-only record kind | Staff with `ViewAgreements` and view rights on the account the answer names (the tool's rule, `GetAgreementBalancePolicy`) | `src/Modules/CrestApps.OrchardCore.Agreements/AI/GetAgreementBalanceTool.cs`, `AgreementRecordKind.cs` |
| Agreement data sets | Report readers with View Agreements | `src/Modules/CrestApps.OrchardCore.Agreements/Reports/AgreementsReportDataSource.cs` |
| Recipes, deployment and the entitlements migration step | Tenant administrator | Agreements recipe steps |
| Background lifecycle (warnings, expiry, recurring invoices) | System | Agreements background tasks |

## Trust boundaries

1. Account to account: an agreement belongs to one account.
2. Staff to agreements: today a permission, not a record scope (see AGR-I2).
3. Portal user to the account's agreements.
4. Agreements to billing: usage turns into invoice lines once.

## Data stores

Agreements catalog (`AgreementsConstants.CollectionName`) with `AgreementIndex`, entitlement balances computed from time entries and tickets, billing plans (Invoicing).

## Controls

| Control | Implemented in |
| --- | --- |
| View, Manage and Renew permissions on every admin action | `AgreementsController.cs` |
| Portal reads only the agreements of the user's account | `AgreementPortalService.cs` |
| State machine of agreement statuses | Agreements lifecycle commands |
| Usage counts once per entry and period; overage and top-ups once per threshold and period | Agreement Billing |
| AI record kind is read-only and returns allow-listed fields | `AgreementRecordKind.cs` |
| The balance AI tool declares its rule ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), checked before it runs: `ViewAgreements`, and view rights on the account the answer names | `src/Modules/CrestApps.OrchardCore.Agreements/AI/Access/GetAgreementBalancePolicy.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| AGR-S1 | Spoofing | A caller who is not signed in reads balances through the AI tool | The tool's rule ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)) needs `ViewAgreements`, which a visitor does not hold, so the call is refused before the tool runs | `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.EveryTool_SaysWhoMayCallIt`, `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementsToolAccessTests.TheBalanceOfAnAccount_NeedsToViewAgreements_AndToViewTheAccount`, `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessPolicyTests.AToolThatNeedsAPermission_RunsForWhoeverHoldsIt_VisitorsIncluded` |
| AGR-T1 | Tampering | An agreement jumps to a status off its lifecycle (for example ended back to active) | The state machine allows only the planned moves; only a draft can be deleted | `CrestApps.OrchardCore.Tests.Agreements.AgreementLifecycleCommandsTests.TheStateMachine_AllowsOnlyThePlannedMoves`, `CrestApps.OrchardCore.Tests.Agreements.AgreementEditorRulesTests.AnAgreementThatCoversNoHours_KeepsNone_AndOnlyADraftCanBeDeleted` |
| AGR-T2 | Tampering | An agent puts another account's agreement on a ticket to draw its hours | Another account's agreement is refused | `CrestApps.OrchardCore.Tests.Tickets.TicketAgreementTests.AnAgent_ChangesOrClearsTheAgreement_OnTheTimeline_AndAnotherAccountsIsRefused` |
| AGR-T3 | Tampering | Usage, overage or top-ups are billed twice by a rerun or a race | Each is written once per entry, threshold and period | `CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingTests.Overage_IsBilledOncePerClosedPeriod_AtTheRateItClosedWith`, `CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingTests.TwoAtOnce_BillTheMonthOnce`, `CrestApps.OrchardCore.Tests.Agreements.AgreementLifecycleCommandsTests.TopUp_OncePerThresholdAndPeriod`, `CrestApps.OrchardCore.Agreements.IntegrationTests.AgreementTopUpTests.TopUp_OncePerThresholdAndPeriod`, `CrestApps.OrchardCore.Agreements.IntegrationTests.AgreementBillingTests.CollectedAutomatically_TheFirstInvoiceIsIssuedAndCharged_Once` |
| AGR-T4 | Tampering | Moving a ticket to another agreement rewrites its past usage | Past time stays on the old agreement | `CrestApps.OrchardCore.Tests.Tickets.TicketAgreementUsageTests.ChangingATicketsAgreement_LeavesItsPastTimeOnTheOldAgreement` |
| AGR-T5 | Tampering | A migration run twice doubles entitlements | The entitlements step writes each once | `CrestApps.OrchardCore.Tests.Agreements.AgreementEntitlementsStepTests.TheStep_WritesTheFixturesEntitlements_ReportsAsExpected_AndASecondRunWritesNothing`, `CrestApps.OrchardCore.Agreements.IntegrationTests.AgreementMigrationTests.EntitlementsStep_RunTwice_WritesEachOnce_ReportMatches` |
| AGR-R1 | Repudiation | Nobody can tell who activated, renewed or ended an agreement | The agreement keeps its audited fields (created and modified by and when), and the Agreements Audit Trail events record adds, changes, removals, status changes, renewals, amendments and top-ups as the user | **Mitigated** (G6): `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.Agreements_RecordAddChangeRemoveAndStatus_AsTheSignedInUser` |
| AGR-I1 | Information disclosure | A portal user reads another account's agreements | The portal reads the user's account only; the isolation harness probes the portal and the account tab | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `PortalAgreementsProbe`, `AccountAgreementsTabProbe`) |
| AGR-I2 | Information disclosure | A staff user with View Agreements reads the agreements of accounts they do not manage | `ViewAccountAgreements` limits staff to the accounts whose account team names them; `ViewAgreements` (every account) is for finance and agreement managers. The list, the account tab and the data sets read through `IAgreementAccessService` | **Mitigated** (G5): `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` |
| AGR-I3 | Information disclosure | The AI tool names an account the caller may not view | The tool's rule refuses a caller who may not view the account the answer names; the record kind returns allow-listed fields | `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementsToolAccessTests.TheBalanceOfAnAccount_NeedsToViewAgreements_AndToViewTheAccount`, `CrestApps.OrchardCore.Tests.Agreements.AI.GetAgreementBalanceToolTests.AnAccountsName_IsGivenOnlyForAnAccount`, `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementRecordKindTests.TheProjection_GivesTheAllowListedFields_AndNamesOtherFeaturesTermsWithoutTheirValues` |
| AGR-D1 | Denial of service | The lifecycle task warns or expires repeatedly | Warnings at 80 and 100 percent once, the end once | `CrestApps.OrchardCore.Tests.Agreements.AgreementsTests.TheLifecycle_WarnsAt80And100PercentOnce_TellsOfTheEndOnce_AndExpiresPastTheEnd` |
| AGR-E1 | Elevation of privilege | A viewer changes agreements | Manage and Renew are separate permissions checked on each action; the AI kind is read-only | `CrestApps.OrchardCore.Tests.Agreements.AI.AgreementRecordKindTests.Agreements_AreAReadOnlyKind_ReadWithViewAgreements_OnTheAgreementsFeature` |
| AGR-E2 | Elevation of privilege | An agreement type of an unknown kind is accepted and skips the rules | Unknown kinds are refused | `CrestApps.OrchardCore.Tests.Agreements.AgreementTypesTests.UnknownKind_Refused` |

## Gaps and follow-ups

- **AGR-I2 (G5):** done in PSA lane hardening-2 for the admin list, the account tab and the data sets. The health signal and the Tickets, Work Orders and Dispatch uses of `ViewAgreements` still need the broad permission (every account), so an account manager with only the narrow one gets nothing there; scoping them is a follow-up. The AI balance tool needs the broad `ViewAgreements` too, with view rights on the account it names (`GetAgreementBalancePolicy`, [#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), so an account manager with only the narrow permission cannot use it.
- **AGR-E1:** no controller test that View Agreements alone cannot run a lifecycle command; the check is in `AgreementsController.cs`. Add one with the follow-up above.
