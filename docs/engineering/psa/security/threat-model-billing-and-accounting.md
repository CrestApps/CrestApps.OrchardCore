# Threat model: billing, invoicing, expenses and accounting sync

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Invoicing (`CrestApps.OrchardCore.Invoicing`: estimates, invoices, credit notes, deposits, recurring plans, billing review, the public estimate and invoice pages, AI tools), Rates (`CrestApps.OrchardCore.Rates`: rate cards, cost rates), Expenses (`CrestApps.OrchardCore.Expenses`: expense reports, receipts, mileage, policies) and Accounting Sync (`CrestApps.OrchardCore.AccountingSync` with its provider packages).

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Admin invoices, estimates, credit notes, deposits, recurring plans | Finance, sales | `src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/InvoicesAdminController.cs`, `EstimatesAdminController.cs`, `CreditNotesAdminController.cs`, `InvoiceDepositsController.cs`, `RecurringPlansAdminController.cs` |
| Public estimate page `estimates/view/{token}` and invoice page `invoices/view/{token}` | Anonymous holder of the signed link | `src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/EstimateController.cs`, `InvoiceController.cs` |
| Portal My Invoices and My Estimates | Portal users who may pay for the party | `src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/MyInvoicesController.cs`, `MyEstimatesController.cs` |
| Invoicing API | API clients | Invoicing API endpoints |
| Invoicing AI tools (issue, void, credit, payments, estimates) | Whoever may use the AI profile or agent that includes them (the tools check no permission); money changes need the caller's own preview token | Invoicing AI tools |
| Billing review (adjust, approve, post, reverse) | Finance | `src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/BillingReviewService.cs` |
| Rate cards and work roles | Rates administrators | Rates admin controllers |
| Expense reports and receipts | Workers, approvers, finance | `src/Modules/CrestApps.OrchardCore.Expenses/Controllers/ExpenseReportsController.cs`, `ExpenseCatalogControllers.cs` |
| Accounting webhook `accounting-sync/webhooks/{provider}` (anonymous) | The chosen accounting provider | `src/Modules/CrestApps.OrchardCore.AccountingSync/Endpoints/AccountingWebhookEndpoint.cs` |
| Accounting mappings and sync log | Finance administrators | `src/Modules/CrestApps.OrchardCore.AccountingSync/Controllers/AccountingMappingsController.cs`, `AccountingSyncLogController.cs` |
| Invoicing, expenses and rates data sets | Report readers | `src/Modules/CrestApps.OrchardCore.Invoicing/Reports/InvoicingDataSource.cs`, `src/Modules/CrestApps.OrchardCore.Expenses/Reports/ExpensesReportDataSource.cs` |

## Trust boundaries

1. Internet to tenant: public estimate and invoice links; the accounting provider's webhook.
2. Customer to the business: what a customer sees (issued invoices billed to a party they may pay for, never costs).
3. Finance separation: issue, approve, void and credit are separate permissions; an invoice above the approval amount needs someone else.
4. The site to the accounting provider: OAuth tokens in Secrets, outbound calls with idempotency keys.

## Data stores

Invoicing catalogs (`InvoicingConstants.CollectionName`) with invoice, estimate and credit-note indexes; the ledger and transactions; rate cards; expense reports and receipts (attachments); the accounting sync queue, mappings and log; OAuth refresh tokens in Orchard Core Secrets.

## Controls

| Control | Implemented in |
| --- | --- |
| Customer visibility: issued invoices billed to a party the user may pay for | `src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceVisibilityService.cs` |
| Public estimate copy without costs; signature hash of the document; estimate page rate limit | `src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/EstimatePublicCopy.cs`, `EstimateController.cs` |
| AI preview tokens: a money-changing tool needs a token previewed by the same user for the same action | `src/Core/CrestApps.OrchardCore.AI.Core/AIActionPreviewTokens.cs` |
| Billing review: adjustments need a reason; posting once; reverse only before issue | `BillingReviewService.cs` |
| Expense access: own reports, approvers and finance | `src/Core/CrestApps.OrchardCore.Expenses.Core/Services/DefaultExpenseAccessService.cs` |
| Cost rates need View Cost Rates, also in the API | Rates resolver and API |
| Accounting webhook: only the chosen provider, HMAC with the webhook key, dedupe by body hash, 256 KB cap, per-IP rate limit (WP16-T01) | `AccountingWebhookEndpoint.cs`, `src/Modules/CrestApps.OrchardCore.AccountingSync/Startup.cs` (`RateLimitsStartup`) |
| Accounting sync: exactly once per record, under concurrency, with retries and a log | `src/Core/CrestApps.OrchardCore.AccountingSync.Core/Services/DefaultAccountingSyncService.cs` |
| Audit Trail events for rates | `src/Modules/CrestApps.OrchardCore.Rates/AuditTrail/RatesAuditTrail.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| BIL-S1 | Spoofing | A forged accounting webhook marks invoices paid | Only signed calls of the chosen provider are accepted; each provider reads only the site's own company or organisation | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Webhooks_SignedWithTheWebhookKey_AreAccepted_AndOthersRefused`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_ReadsTheWebhookOfTheSitesCompanyOnly`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Xero_ReadsTheInvoiceEventsOfTheSitesOrganisationOnly` |
| BIL-S2 | Spoofing | A guessed or altered public link opens an estimate or an invoice | Signed purpose-bound tokens | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AnExpiredAlteredOrMissingToken_HoldsNothing` |
| BIL-S3 | Spoofing | A money-changing AI tool runs on a preview made by another user or for another action | Preview tokens are taken once and bound to the caller, the action and the fingerprint | `CrestApps.OrchardCore.Tests.Invoicing.AI.AIActionPreviewTokensTests.TakeAsync_TakesATokenOnce`, `CrestApps.OrchardCore.Tests.Invoicing.AI.AIActionPreviewTokensTests.TakeAsync_RefusesAnotherPurposeCallerOrFingerprint_AndAnExpiredToken`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesATokenPreviewedByAnotherUser`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesATokenPreviewedForAnotherAction` |
| BIL-T1 | Tampering | An accepted estimate is changed after the customer signed | The signature hash matches the document; options change only while the estimate can be answered | `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.SignatureHash_MatchesDocument`, `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.ChoosingOptions_ChangesTheTotals_OnlyWhileTheEstimateCanBeAnswered` |
| BIL-T2 | Tampering | An issued invoice is edited or voided after payment | Only a draft is edited; void only while nothing is paid; void with an issued credit note is refused | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLifecycleTests.CanEdit_OnlyADraft`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLifecycleTests.CanVoid_AnOpenInvoice_OnlyWhileNothingIsPaid`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceCommandServiceTests.Void_RightAfterAPaymentTheInvoiceDoesNotShowYet_IsRefused`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceCommandServiceTests.Void_WithAnIssuedCreditNote_IsRefused` |
| BIL-T3 | Tampering | Billing review adjusts amounts silently or posts twice | An adjustment needs a reason; posting is once; reverse after issue is refused | `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Adjust_WithoutReason_Refused`, `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Post_Twice_PostsEachItemOnce`, `CrestApps.OrchardCore.Tests.Invoicing.BillingReviewTests.Reverse_BeforeIssue_BackToApproved_AfterIssue_Refused`, `CrestApps.OrchardCore.Psa.IntegrationTests.BillingReviewPostingTests.Post_Twice_Once`, `CrestApps.OrchardCore.Psa.IntegrationTests.BillingReviewPostingTests.ReverseThenRepost_StillOnce` |
| BIL-T4 | Tampering | A concurrent ledger change is swallowed | A concurrency failure fails the ledger command | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceLedgerConsistencyTests.AConcurrentChangeToTheTransaction_FailsTheLedgerCommand_AndIsNotSwallowed` |
| BIL-T5 | Tampering | An invoice or payment is synced to the accounting system twice, or a webhook replay records a payment twice | Exactly once under concurrency; payments imported once; dedupe of webhook bodies | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.IssuedInvoice_AskedForConcurrently_IsQueuedAndSentOnce`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.Payment_CheckedConcurrently_IsRecordedOnce`, `CrestApps.OrchardCore.Psa.IntegrationTests.AccountingSyncTests.IssuedInvoice_AndItsPayment_AreSyncedExactlyOnce_UnderConcurrency` |
| BIL-T6 | Tampering | A rate card overlapping another, or edited while active, changes past prices | Overlaps refused; imports into an active card refused | `CrestApps.OrchardCore.Tests.Rates.RateCardsTests.Activate_OverlappingSameScopeAndCurrency_Refused`, `CrestApps.OrchardCore.Tests.Rates.RatesIntegrationPointsTests.Import_IntoActiveCard_Refused` |
| BIL-T7 | Tampering | An estimate's margin or discount is changed after approval | Low margin or high discount needs approval; a change after approval needs it again | `CrestApps.OrchardCore.Tests.Invoicing.EstimateMarginApprovalTests.LowMargin_RequiresApproval`, `CrestApps.OrchardCore.Tests.Invoicing.EstimateMarginApprovalTests.ChangedAfterApproval_NeedsApprovalAgain` |
| BIL-R1 | Repudiation | An issuer approves their own large invoice | An invoice at the approval amount is issued only once someone else approves it | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceApprovalTests.AnInvoiceAtTheApprovalAmount_IsIssuedOnlyOnceSomeoneElseApprovesIt`, `CrestApps.OrchardCore.Tests.Invoicing.AI.DecideInvoiceApprovalToolTests.DecideInvoiceApproval_RefusesTheCallersOwnSubmission` |
| BIL-R2 | Repudiation | Sync failures are lost | A validation error is read into the sync log and not retried; a provider outage retries and then gives up visibly | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Xero_AValidationError_IsReadForTheSyncLog_AndNotRetried`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.ProviderDown_AfterTheLastAttempt_GivesUp_AndCanBeRetried` |
| BIL-R3 | Repudiation | Expense report decisions and money events are not in the Audit Trail | Expense reports keep their audited fields and the approvals record decisions; the Expenses Audit Trail events record adds, changes, removals, submission, approval, rejection and reimbursement. Invoice issue, void and credit have no Audit Trail event of their own (the invoice keeps who did it and when) | **Partly mitigated** (G6): `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.ExpenseReports_RecordAddChangeRemoveAndEachDecision` |
| BIL-I1 | Information disclosure | A customer sees invoices of another party, drafts or staff notes | Issued invoices billed to a party the customer may pay for; the API leaves out staff notes | `CrestApps.OrchardCore.Tests.Invoicing.InvoiceVisibilityTests.TheCustomer_SeesTheIssuedInvoicesBilledToThemAndToTheirAccount_Only`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceVisibilityTests.OneInvoice_IsSeenOnlyWhenIssuedAndBilledToAPartyTheCustomerMayPayFor`, `CrestApps.OrchardCore.Tests.Invoicing.InvoicingApiTests.ACustomer_SeesOnlyTheirOwnIssuedInvoices_WithoutStaffsNote` |
| BIL-I2 | Information disclosure | The public estimate shows costs | The public copy has no cost | `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.PublicPage_NoCost` |
| BIL-I3 | Information disclosure | Cost rates reach users without View Cost Rates | The API leaves out cost; role templates give cost rates to finance roles only | `CrestApps.OrchardCore.Tests.Rates.RateResolverTests.Api_WithoutViewCostRates_OmitsCost`, `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.RoleTemplates_CostRatesOnlyForFinanceRoles` |
| BIL-I4 | Information disclosure | A worker opens another person's receipt | Access denied to others | `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportTests.Receipt_AccessDeniedToOthers` |
| BIL-I5 | Information disclosure | A staff user with View Invoices lists invoices of accounts they do not handle | `ViewAccountInvoices` limits staff to the invoices billed to the accounts whose account team names them; `ViewInvoices` (every account) is finance's. The admin list and pages and the data sets read through `IInvoiceAccessService` | **Mitigated** (G5): `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` |
| BIL-I6 | Information disclosure | An OAuth refresh token or a webhook key leaks through logs or exports | Tokens are kept in Secrets and rotated | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_CreatesAnInvoice_WithItsRequestId_AndKeepsTheRotatedRefreshToken`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_ARevokedRefreshToken_FailsUntilTheConnectionIsRenewed` |
| BIL-D1 | Denial of service | The anonymous accounting webhook is flooded | Per-IP rate-limit group of 300 calls a minute; Accounting Sync depends on Rate Limits; 256 KB cap | `CrestApps.OrchardCore.Tests.Psa.PsaWebhookRateLimitTests.TheAccountingWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress`, `CrestApps.OrchardCore.Tests.Psa.PsaWebhookRateLimitTests.TheFeaturesWithAWebhookEndpoint_TurnOnRateLimits` |
| BIL-D2 | Denial of service | An old accounting webhook is replayed | The body hash dedupes an identical delivery within the seven-day tombstones; the inbox refuses a delivery whose signed change time is older than its 72-hour freshness window | **Mitigated** (G8): `CrestApps.OrchardCore.Tests.Modules.Webhooks.ProviderWebhookInboxFreshnessTests`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests` |
| BIL-E1 | Elevation of privilege | A user without the permission issues, voids or credits through the API or AI | The API checks each action's own permission inline. The AI tools check no permission by design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): who may use them is decided by the AI profile or agent; the business controls stay (the caller's own preview token, another person's approval of large invoices) | `CrestApps.OrchardCore.Tests.Invoicing.InvoicingApiTests.WithoutThePermission_TheAnswerIsForbidden`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_VoidsForAnAnonymousCallerHoldingNoPermission_WithTheTokenOfTheirOwnPreview`, `CrestApps.OrchardCore.Tests.Invoicing.AI.VoidInvoiceToolTests.VoidInvoice_RefusesATokenPreviewedByAnotherUser` |
| BIL-E2 | Elevation of privilege | An AI tool charges a saved card when issuing | Issuing a draft that charges a saved card is refused | `CrestApps.OrchardCore.Tests.Invoicing.AI.IssueInvoiceToolTests.IssueInvoice_RefusesADraftThatChargesASavedCard` |
| BIL-E3 | Elevation of privilege | A mapping points a record at another record's accounting id | A record mapped already is refused | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.AMappingOfARecordMappedAlready_IsRefused` |

## Gaps and follow-ups

- **BIL-D1 (G1): fixed in WP16-T01.** The accounting webhook took anonymous calls with no limit; it is now in a per-IP rate-limit group and Accounting Sync depends on Rate Limits.
- **BIL-I5 (G5):** done in PSA lane hardening-2 for the admin invoice list and pages, the account Invoices section and the invoice data sets. Estimates, recurring plans, statements, credit notes and the API still need `ViewInvoices`; scoping them is a follow-up. The AI tools check no permission and are not scoped ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)).
- **BIL-R3:** Audit Trail events for invoice issue, void and credit.
