# PSA security: threat models, ASVS checklists and runbooks

This folder holds the security work of WP16 (PSA implementation guide, section 20; plan sections 16, 23 and 24).

| Task | Document | State |
| --- | --- | --- |
| T01 Threat models | One STRIDE model per bounded context, listed below | Written from the code on `psa/wp16a-security`; to be reviewed |
| T02 ASVS 5.0 L2 | [`asvs/`](asvs/README.md): one checklist per module | Every cited test verified to exist; unproven items listed with a plan |
| T03 Penetration test | [`penetration-test-runbook.md`](penetration-test-runbook.md) | **Not executed.** Runbook and readiness only |
| T05 Disaster recovery | [`disaster-recovery-runbook.md`](disaster-recovery-runbook.md) | **Not executed.** Runbook and readiness only |
| T06 Evidence exports | [`evidence-exports.md`](evidence-exports.md) | Access Review data source added; every other source documented |

## How the threat models are built

Each model follows the same layout:

1. **Scope**: the modules and features of the context.
2. **Entry points**: every way data gets in or out (admin pages, portal pages, APIs, AI tools, data sets, webhooks, mailboxes, background tasks), with the file that implements it.
3. **Trust boundaries** and **data stores**.
4. **Controls**: each existing control with the file that implements it.
5. **Threats**: one row per STRIDE threat (Spoofing, Tampering, Repudiation, Information disclosure, Denial of service, Elevation of privilege), with the mitigation and the test that proves it. A threat with no proving test is marked **Open risk**.
6. **Gaps and follow-ups**.

Test names are full names. Unit tests live in `tests/CrestApps.OrchardCore.Tests` (namespace prefix `CrestApps.OrchardCore.Tests.`), integration tests in `tests/CrestApps.OrchardCore.Psa.IntegrationTests` (prefix `CrestApps.OrchardCore.Psa.IntegrationTests.`). Every name in this folder was checked with `git grep` when it was written; `PsaSecurityDocsTests` (see the ASVS README) fails when a cited test disappears.

## The models

| Context | Model |
| --- | --- |
| Accounts and parties | [threat-model-accounts-and-parties.md](threat-model-accounts-and-parties.md) |
| Tickets and e-mail intake | [threat-model-tickets-and-email-intake.md](threat-model-tickets-and-email-intake.md) |
| Agreements and entitlements | [threat-model-agreements-and-entitlements.md](threat-model-agreements-and-entitlements.md) |
| Time and approvals | [threat-model-time-and-approvals.md](threat-model-time-and-approvals.md) |
| Projects and resource planning | [threat-model-projects-and-resource-planning.md](threat-model-projects-and-resource-planning.md) |
| Billing, invoicing, expenses and accounting sync | [threat-model-billing-and-accounting.md](threat-model-billing-and-accounting.md) |
| Procurement and inventory | [threat-model-procurement-and-inventory.md](threat-model-procurement-and-inventory.md) |
| Portal | [threat-model-portal.md](threat-model-portal.md) |
| Integrations (RMM, data connectors, webhooks) | [threat-model-integrations.md](threat-model-integrations.md) |
| AI suggestions | [threat-model-ai-suggestions.md](threat-model-ai-suggestions.md) |
| Analytics | [threat-model-analytics.md](threat-model-analytics.md) |

## Shared controls

Every context relies on these platform controls. The context models cite them by name instead of repeating them.

| Control | What it does | Implemented in | Proved by |
| --- | --- | --- | --- |
| Tenant isolation | Each tenant is an Orchard shell with its own database or table prefix | Orchard Core shells | `CrestApps.OrchardCore.Psa.IntegrationTests.TenantIsolationTests.TwoTenants_DoNotSeeEachOthersRecords` |
| Account isolation harness | Every list, data set and AI tool of a record family runs as fixture users of two accounts; any foreign record fails | `tests/CrestApps.OrchardCore.Tests/Architecture/Isolation/IsolationProbes.cs` | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.EachSide_SeesItsOwnRecords` |
| Antiforgery | No POST-capable controller action opts out of antiforgery | Orchard Core MVC filters | `CrestApps.OrchardCore.Tests.Architecture.AdminPostAntiforgeryArchitectureTests.NoPostCapableControllerActionOptsOutOfAntiforgery` |
| Session policy | 30 minutes idle, 12 hours at most, MFA for permission holders and flagged accounts | `src/Modules/CrestApps.OrchardCore.Users/Services/SessionPolicy.cs`, `SessionPolicyTwoFactorHandler.cs` | `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.Idle31Minutes_RequiresSignIn`, `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.IssuedThirteenHoursAgo_RequiresSignIn`, `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.PermissionHolderWithout2fa_RedirectedToEnrolment` |
| Signed links | Purpose-bound, expiring, tamper-evident tokens for links sent by e-mail | `src/Core/CrestApps.OrchardCore.Core/Services/SignedTokenService.cs`, `SiteUrlGenerator.cs` | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AToken_HoldsItsValue_ForItsPurposeOnly`, `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AnExpiredAlteredOrMissingToken_HoldsNothing`, `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.ATokenFromAnotherSitesKeys_HoldsNothing` |
| Secrets in records and settings | Data Protection with a purpose; only a masked hint is shown | `src/Core/CrestApps.OrchardCore.Core/Security/DataProtectionSensitiveValueProtector.cs`, `ProtectedSettingExtensions.cs` | `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.Unprotect_WithAnotherPurpose_Throws`, `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.ToString_OfAProtectedValue_ShowsOnlyTheMask`, `CrestApps.OrchardCore.Tests.Core.Services.ProtectedSettingExtensionsTests.ASettingProtectedWithOtherKeys_ThrowsOrIsTreatedAsNotEntered` |
| Attachments | Type by bytes, size and count limits, scanner hook, owner-kind access, signed download links | `src/Core/CrestApps.OrchardCore.Attachments.Core/Services/DefaultAttachmentAccessService.cs`, `src/Modules/CrestApps.OrchardCore.Attachments/Endpoints/AttachmentDownloadEndpoint.cs` | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AFileWhoseBytesMatchNoFormat_IsRefused_EvenWithAPictureName`, `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.ADownload_NeedsTheOwnersPermission_OrAGenuineSignedLink`, `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AGuest_GetsTheSameAnswerForAnUnknownIdAsForAFileTheyMayNotRead` |
| Webhook inbox | Durable inbox, dedupe by delivery id, retries, dead letters | `src/Core/CrestApps.OrchardCore.Webhooks.Core/Services/ProviderWebhookInbox.cs` | `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.AcceptAsync_WhenDeliveryAlreadyExists_ReturnsDuplicateWithoutWriting`, `CrestApps.OrchardCore.Tests.Architecture.ProviderWriteIdempotencyArchitectureTests.EveryWebhookInboxHandler_HasATestThatDeliversTheSameEventTwice` |
| Webhook signatures | HMAC with constant-time comparison | `src/Core/CrestApps.OrchardCore.Webhooks.Core/Signatures/HmacWebhookSignatureValidator.cs` | `CrestApps.OrchardCore.Tests.Modules.Webhooks.WebhookSignatureValidatorTests.HmacSha256Hex_AcceptsTheSendersSignature_AndRefusesATamperedBody` |
| Outbound egress guard | No request to loopback or a sibling tenant from a child tenant | `src/Core/CrestApps.OrchardCore.TenantHierarchy.Core/Guards/EgressGuard.cs`, `src/Core/CrestApps.OrchardCore.DataConnectors.Core/Http/DataConnectorNetwork.cs` | `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.EgressGuardTests.RequestToALoopbackAddress_FromAChild_IsRefused`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.ResolveAllowedAsync_RefusesALoopbackHost_ByDefault` |
| CSV formula injection | Cells that start like a formula are neutralized | `src/Core/CrestApps.OrchardCore.Reports.Core/Services/CsvReportExportFormat.cs` | `CrestApps.OrchardCore.Tests.Regression.CsvFormulaInjectionTests.ReportCsvExport_GuardsACellThatStartsLikeAFormula` |
| Rate limits on anonymous posts | Features that take anonymous posts depend on Rate Limits and register a group per endpoint | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/RateLimitsStartup.cs`, the RMM and Accounting Sync `RateLimitsStartup` (WP16-T01) | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheFeaturesWithAnonymousPosts_TurnOnRateLimits_SoTheirLimitsAlwaysApply`, `CrestApps.OrchardCore.Tests.Psa.PsaWebhookRateLimitTests.TheFeaturesWithAWebhookEndpoint_TurnOnRateLimits` |
| Role templates | PSA roles grant only known permissions; cost rates only to finance roles | `src/Modules/CrestApps.OrchardCore.Psa/Recipes/psa.recipe.json` | `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.RoleTemplates_NoUnknownPermissions`, `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.RoleTemplates_CostRatesOnlyForFinanceRoles` |
| AI tool authorization | Every admin AI tool checks the caller inline; writes that change money need a preview token | `src/Core/CrestApps.OrchardCore.AI.Core/AIActionPreviewTokens.cs` and each tool | `CrestApps.OrchardCore.Tests.Invoicing.AI.AIActionPreviewTokensTests.TakeAsync_RefusesAnotherPurposeCallerOrFingerprint_AndAnExpiredToken`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesATokenPreviewedByAnotherUser` |
| Audit Trail | Sign-ins, user changes, content changes and the PSA events listed per context; 400-day retention in the `Psa` recipe (WP16-T06) | Orchard Core Audit Trail; `src/Modules/CrestApps.OrchardCore.Psa/Recipes/psa.recipe.json` | `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.PsaRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| Access review | Users, roles, permissions, last sign-in and memberships for a reviewer with View Access Review | `src/Modules/CrestApps.OrchardCore.Users/AccessReview/` (WP16-T06) | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.NoIsolationWorldUser_ReadsTheAccessReview_ItNeedsViewAccessReview` |

## Gaps found and what was done

Small gaps were fixed in this lane with a test. Larger ones are follow-ups.

| # | Gap | Context | Action |
| --- | --- | --- | --- |
| G1 | The RMM and Accounting Sync webhook endpoints took anonymous calls with no rate limit | Integrations, billing | **Fixed (WP16-T01).** Both endpoints are in a per-IP rate-limit group; both features depend on Rate Limits. `CrestApps.OrchardCore.Tests.Psa.PsaWebhookRateLimitTests` |
| G2 | The secret redaction of AI suggestion input had no direct test, and neither the "decided once" rule nor who may see and decide a suggestion had a test of its own | AI suggestions | **Fixed (WP16-T01).** `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests` |
| G3 | The `Psa` recipe left the Audit Trail off, so sign-ins and user changes were not recorded | All | **Fixed (WP16-T06).** The recipe turns on `OrchardCore.AuditTrail`, `OrchardCore.Users.AuditTrail` and keeps events 400 days |
| G4 | No reviewer could list users with their roles, permissions, last sign-in and memberships in one place | All | **Fixed (WP16-T06).** Access Review data source |
| G5 | Agreements and the admin invoice lists are scoped by permission only, not by account or account manager (plan 16.2) | Agreements, billing | **Fixed (PSA lane hardening-2).** New narrow permissions `ViewAccountAgreements` and `ViewAccountInvoices` (implied by `ViewAgreements` and `ViewInvoices`, which keep meaning every account) limit staff to the accounts whose account team names them (`IAccountScopeService` over the new `AccountTeamIndex`). `IAgreementAccessService` and `IInvoiceAccessService` scope the agreements list, the account Agreements tab, the register, amendments, balances and recurring lines data sets, the admin invoice list and pages, the account Invoices section and the invoices, lines and taxes data sets; the PSA Account Manager role holds the narrow permissions. A data set that narrows its rows no longer groups in the database. Rates, billing review and everyone's expenses stay tenant-wide finance permissions (plan 16.2, M05 I, M15 I). `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.AccountScopedDataSet_DoesNotCountAnotherAccountsRecordsInTheDatabase`, `CrestApps.OrchardCore.Tests.Agreements.AgreementAccessServiceTests`, `CrestApps.OrchardCore.Tests.Modules.Accounts.AccountScopeServiceTests` |
| G6 | No Audit Trail events for Agreements, Projects, Expenses, Inventory, Resource Planning, AI suggestions | Several | **Fixed (PSA lane hardening-2).** Each module has an Audit Trail startup (`[RequireFeatures(OrchardCore.AuditTrail)]`) whose handler records adds, changes, removals and status changes of agreements (with renewals, amendments and top-ups), projects (with baselines and change orders), expense reports (with each decision), purchase requisitions and purchase orders (a new `IPurchaseOrderObserver` seam in the purchase order store), allocations, and decisions on AI suggestions. `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests`, `CrestApps.OrchardCore.Tests.Inventory.PurchaseOrderStoreObserverTests` |
| G7 | Role, permission, feature and settings changes are not audited (Orchard Core audits content and user events only) | All | **Fixed (PSA lane hardening-2).** Orchard Core 4 has no Audit Trail events for these, so enabling a feature would not help. A "Security configuration" Audit Trail category in the Users module (with the Access Review, which the `Psa` recipe turns on) records roles added, changed (with the permissions they grant) and removed, features turned on and off, and each valid save of a site settings group. Settings written by a recipe or by code outside the settings editor are not recorded. `CrestApps.OrchardCore.Tests.Users.SecurityConfigurationAuditTrailTests` |
| G8 | The RMM and accounting webhooks check the signature and dedupe, but do not refuse an old delivery by its timestamp | Integrations, billing | Follow-up: a freshness window per provider where the provider signs a timestamp |
| G9 | The approval decision link (`approvals/decision/{token}`) takes anonymous GETs and POSTs with no rate limit | Time and approvals | Follow-up (Approvals is in another lane's area): add a rate-limit group like the ticket portal's |
| G10 | The Audit Trail events of Approvals and Rates have no test of their own | Time and approvals, billing | **Fixed (PSA lane hardening-2).** `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.ApprovalPolicies_RecordAddChangeAndRemove_WithTheirApprovers`, `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.WorkRolesAndRateCards_RecordAddChangeAndRemove_WithTheRates` |
| G11 | Analytics (Psa.Analytics) is not on this branch | Analytics | The model covers the Reports data sources and Report Builder; review again when Psa.Analytics merges |
| G12 | The expense and time-approval data sets read through their access services, but no isolation probe runs them | Analytics, time, billing | **Closed (WP15-T01, checked in PSA lane hardening-2).** The isolation harness probes the time entries, time-approval compliance and expense reports data sets as each side's users, and the everyone's-expenses data set behind `ViewAllExpenses`: `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes "Time approval: time entries data set", "Time approval: compliance data set", "Expenses: expense reports data set"), `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.PermissionScopedDataSet_ShowsNothingWithoutItsPermission` (probe "Expenses: expenses data set") |
| G13 | Asking for AI suggestions has no per-user limit, and the model-failure path has no test | AI suggestions | Follow-up: a per-user rate-limit group on suggestion requests and a failure-path test |
